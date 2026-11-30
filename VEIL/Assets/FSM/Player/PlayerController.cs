using AulaFSM.Core;
using AulaFSM.Enemy;
using AulaFSM.Visuals;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace AulaFSM.Player
{
    /// <summary>
    /// Controlador do jogador (assassino). NÃO tem lógica de comportamento com "ifs" gigantes:
    /// lê o input, calcula o caminho e delega tudo na máquina de estados.
    ///
    /// Controlo: clicar/arrastar no chão para mover (com pathfinding à volta das caixas).
    /// Ao chegar perto de um guarda numa POSIÇÃO VÁLIDA (por trás/lado, sem paredes), o ataque é automático.
    ///
    /// Estados: Parado, Andar, Atacar, Ferido, Morto.
    /// </summary>
    [RequireComponent(typeof(CharacterController), typeof(Health))]
    public class PlayerController : MonoBehaviour, IStateMachineOwner
    {
        [Header("Movimento (clique do rato)")]
        public float moveSpeed = 6.5f;
        public float rotationSpeed = 900f;
        public float gravity = -25f;
        public float repathInterval = 0.08f;

        [Header("Ataque automático (stealth)")]
        public float killRange = 1.8f;
        public float attackDuration = 0.42f;
        [Tooltip("Dano da faca num ataque de frente/lado (elimina guardas com 100 de vida ou menos). Pelas costas é sempre instantâneo.")]
        public float knifeDamage = 100f;
        [Tooltip("Tolerância extra de distância ao revalidar o golpe no momento do impacto.")]
        public float hitValidationTolerance = 0.6f;
        [Tooltip("Ao clicar num guarda, o jogador tenta chegar a este ponto atrás dele.")]
        public float approachBehindDistance = 1.1f;

        [Header("Dano recebido")]
        public float hurtDuration = 0.25f;
        public float invulnerabilityAfterHit = 0.15f; // curta: o fogo contínuo dos guardas acerta quase todos os tiros

        [Header("Referências visuais")]
        public Transform model;        // corpo (roda ao morrer)
        public Transform swordPivot;   // faca (roda ao atacar)
        public Renderer bodyRenderer;

        // ------------------------------------------------------------------ Dados partilhados com os estados
        public CharacterController Controller { get; private set; }
        public Health Health { get; private set; }
        public StateMachine StateMachine { get; private set; }
        public string DisplayName => "Player";

        public Vector3 MoveInput { get; private set; }       // direção até ao próximo ponto do caminho
        public bool HasMoveInput => _hasPath;
        public EnemyAI AttackTarget { get; private set; }    // guarda que pode ser eliminado agora (posição válida)
        public bool HasTargetInRange => AttackTarget != null;
        public Vector3 LastHitSource { get; private set; }

        /// <summary>Guarda em que o jogador clicou: persegue-o até o eliminar.</summary>
        public EnemyAI ChaseTarget { get; private set; }

        // Caminho atual (usado pelo PathVisual para desenhar o trajeto no chão)
        public Vector3[] PathCorners => _corners;
        public int PathCornerIndex => _cornerIndex;
        public Vector3 Destination => _hasPath ? _corners[_corners.Length - 1] : transform.position;

        /// <summary>Os guardas "ouvem" o jogador quando ele ataca.</summary>
        public bool IsMakingNoise => StateMachine.CurrentState == _attack;

        /// <summary>Objeto em que o jogador clicou (terminal, câmara, porta…): vai até ele e interage.</summary>
        public Mission.Interactable InteractTarget { get; private set; }
        public bool IsInteracting => StateMachine.CurrentState == _interact;
        public PlayerInteractState InteractState => _interact;

        /// <summary>Resultado do último destino pedido (para o indicador de movimento no chão).</summary>
        public enum PathResult { Valid, Partial, Unreachable }
        public struct PathFeedback
        {
            public Vector3 Requested;   // onde o jogador clicou
            public Vector3 Reachable;   // onde o caminho realmente acaba
            public PathResult Result;
            public float Time;
            public bool FromClick;      // clique (true) ou arrastar (false)
        }
        public PathFeedback LastPath { get; private set; }

        // Estados
        private PlayerIdleState _idle;
        private PlayerMoveState _move;
        private PlayerAttackState _attack;
        private PlayerHurtState _hurt;
        private PlayerDeadState _dead;
        private PlayerInteractState _interact;

        // Caminho (NavMesh)
        private NavMeshPath _path;
        private Vector3[] _corners = new Vector3[0];
        private int _cornerIndex;
        private bool _hasPath;
        private float _repathTimer;
        private Vector3 _requestedDestination;

        // Seguir o caminho / deteção de bloqueio
        private const float CornerReachDistance = 0.12f;  // só "chega" a um canto quando está mesmo nele…
        private const float StuckCheckInterval = 0.35f;   // …porque os atalhos seguros são feitos por linha de visão no NavMesh
        private float _repairCooldown;
        private float _progressTimer;
        private Vector3 _lastProgressPos;
        private int _stuckRetries;

        private bool _dragAllowed;   // arrastar só depois de um clique no chão (não num objeto nem no painel de hacking)
        private bool _hurtPending;
        private float _verticalVelocity;
        private Color _baseColor;
        private Renderer[] _modelRenderers;
        private bool _visible = true;

        private PlayerAnimator _animator;

        /// <summary>O corpo é animado por um Animator (modelo 3D): os estados não o animam à mão.</summary>
        public bool Animated => _animator != null && _animator.Active;

        private void Awake()
        {
            _animator = GetComponent<PlayerAnimator>();
            Controller = GetComponent<CharacterController>();
            Health = GetComponent<Health>();
            Health.Damaged += OnDamaged;
            if (bodyRenderer != null) _baseColor = bodyRenderer.material.color;
            _path = new NavMeshPath();

            BuildStateMachine();
        }

        /// <summary>
        /// TODO o "cérebro" do jogador está aqui: que estados existem e quando se muda entre eles.
        /// </summary>
        private void BuildStateMachine()
        {
            _idle = new PlayerIdleState(this);
            _move = new PlayerMoveState(this);
            _attack = new PlayerAttackState(this);
            _hurt = new PlayerHurtState(this);
            _dead = new PlayerDeadState(this);
            _interact = new PlayerInteractState(this);

            StateMachine = new StateMachine("Player");

            // Transições globais (prioridade máxima, por esta ordem)
            StateMachine.AddAnyTransition(_dead, () => Health.IsDead, "vida chegou a 0");
            StateMachine.AddAnyTransition(_hurt, () => !Health.IsDead && ConsumeHurt(), "levou um tiro");

            // Parado
            StateMachine.AddTransition(_idle, _attack, () => HasTargetInRange, "guarda vulnerável ao alcance");
            StateMachine.AddTransition(_idle, _interact, () => CanInteractNow, "chegou ao objeto");
            StateMachine.AddTransition(_idle, _move, () => HasMoveInput, "clicou no chão");

            // Andar
            StateMachine.AddTransition(_move, _attack, () => HasTargetInRange, "guarda vulnerável ao alcance");
            StateMachine.AddTransition(_move, _interact, () => CanInteractNow, "chegou ao objeto");
            StateMachine.AddTransition(_move, _idle, () => !HasMoveInput, "chegou ao destino");

            // Interagir (o jogador fica vulnerável: não ataca automaticamente)
            StateMachine.AddTransition(_interact, _move, () => HasMoveInput, "abandonou a interação");
            StateMachine.AddTransition(_interact, _idle, () => _interact.IsFinished, "interação terminou");

            // Atacar
            StateMachine.AddTransition(_attack, _idle, () => _attack.IsFinished, "golpe terminou");

            // Ferido
            StateMachine.AddTransition(_hurt, _move, () => _hurt.IsFinished && HasMoveInput, "recuperou (continua a andar)");
            StateMachine.AddTransition(_hurt, _idle, () => _hurt.IsFinished, "recuperou");

            StateMachine.SetState(_idle);
        }

        private void Update()
        {
            // Em pausa fica tudo congelado: o caminho e o alvo perseguido mantêm-se para quando retomar
            if (GameManager.Instance != null && GameManager.Instance.IsPaused) return;

            bool canAct = GameManager.Instance == null || GameManager.Instance.IsPlaying;
            ReadInput(canAct);
            FollowPath();
            FindAttackTarget(canAct);
            CheckInteractTarget();
            StateMachine.Tick(Time.deltaTime);
            UpdateBlink();
        }

        // ------------------------------------------------------------------ Interação com objetos

        private bool InInteractRange => InteractTarget != null && InteractTarget.FlatDistance(transform.position) <= InteractTarget.interactRadius;

        /// <summary>Chegou ao objeto clicado e ele aceita a interação agora.</summary>
        private bool CanInteractNow => InInteractRange && InteractTarget.NeedsInteraction && InteractTarget.CanStart(this, out _);

        /// <summary>Esquece o objeto se deixou de fazer sentido (concluído, recusado ao chegar, apanha-se ao passar).</summary>
        private void CheckInteractTarget()
        {
            if (InteractTarget == null || IsInteracting) return;
            if (InteractTarget == null || !InteractTarget.isActiveAndEnabled || InteractTarget.Completed) { InteractTarget = null; return; }
            if (!InInteractRange) return;
            if (!InteractTarget.NeedsInteraction) { InteractTarget = null; return; }   // cartões e saída: basta lá chegar
            if (!InteractTarget.CanStart(this, out _)) { InteractTarget = null; ClearPath(); }   // ex.: porta sem cartão
        }

        /// <summary>Ir até um objeto e interagir com ele (o mesmo que clicar nele).</summary>
        public void ApproachInteractable(Mission.Interactable interactable)
        {
            ChaseTarget = null;
            InteractTarget = interactable;
            _dragAllowed = false;
            // o objeto é um obstáculo: o caminho acaba ao lado dele (é o esperado, não "interrompido")
            bool reached = SetDestination(interactable.transform.position, true);
            var lp = LastPath;
            if (reached && interactable.FlatDistance(lp.Reachable) <= interactable.interactRadius + 0.3f) lp.Result = PathResult.Valid;
            lp.Requested = lp.Reachable;
            LastPath = lp;
        }

        /// <summary>Chamado pelo estado Interagir ao sair.</summary>
        public void ClearInteraction(Mission.Interactable target)
        {
            if (InteractTarget == target) InteractTarget = null;
        }

        /// <summary>Recalcula o percurso atual (ex.: uma porta abriu-se a meio do caminho).</summary>
        public void RefreshPath()
        {
            if (_hasPath) SetDestination(_requestedDestination);
        }

        // ------------------------------------------------------------------ Input (rato)

        private void ReadInput(bool canAct)
        {
            var mouse = Mouse.current;

            if (!canAct || Health.IsDead)
            {
                ClearPath();
                ChaseTarget = null;
                InteractTarget = null;
                _dragAllowed = false;
                return;
            }

            // O alvo morreu (ou desapareceu): pára a perseguição
            if (ChaseTarget != null && (ChaseTarget.Health.IsDead || !ChaseTarget.isActiveAndEnabled))
            {
                ChaseTarget = null;
                ClearPath();
            }

            if (mouse == null) return;

            _repathTimer -= Time.deltaTime;
            Vector2 mousePos = mouse.position.ReadValue();
            bool clicked = mouse.leftButton.wasPressedThisFrame;
            if (!mouse.leftButton.isPressed) _dragAllowed = false;

            // Durante o hacking, os cliques no painel do minijogo pertencem ao minijogo
            if (clicked && IsInteracting && Mission.MissionHUD.HackPanelContains(new Vector2(mousePos.x, Screen.height - mousePos.y)))
                clicked = false;

            if (clicked && TryGetMouseGroundPoint(mousePos, out var clickPoint))
            {
                _dragAllowed = false;
                // Clicou num guarda? → perseguir até o eliminar.  Num objeto? → ir até ele e interagir.
                var enemy = FindEnemyUnderCursor(mousePos, clickPoint, out var interactable);
                if (enemy != null)
                {
                    ChaseTarget = enemy;
                    InteractTarget = null;
                    _repathTimer = 0f;
                    Sfx.Play(Sfx.Click, 0.5f, 1.3f);
                }
                else if (interactable != null)
                {
                    ApproachInteractable(interactable);
                    Sfx.Play(Sfx.Click, 0.4f, 1.15f);
                }
                else
                {
                    ChaseTarget = null;
                    InteractTarget = null;
                    _dragAllowed = true;
                    if (SetDestination(clickPoint, true)) Sfx.Play(Sfx.Click, 0.35f);
                    else Sfx.Play(Sfx.UiBack, 0.35f, 0.8f, 0f);
                }
            }
            else if (_dragAllowed && ChaseTarget == null && mouse.leftButton.isPressed && _repathTimer <= 0f)
            {
                // Manter carregado e arrastar: o destino segue o rato
                _repathTimer = repathInterval;
                if (TryGetMouseGroundPoint(mousePos, out var dragPoint)) SetDestination(dragPoint);
            }

            // A perseguir: recalcula o caminho porque o guarda está a mexer-se.
            // O destino é um ponto ATRÁS do guarda (se for alcançável), para facilitar o ataque pelas costas.
            if (ChaseTarget != null && _repathTimer <= 0f)
            {
                _repathTimer = 0.12f;
                Vector3 behind = ChaseTarget.transform.position - ChaseTarget.transform.forward * approachBehindDistance;
                if (!SetDestination(behind)) SetDestination(ChaseTarget.transform.position);
            }
        }

        /// <summary>
        /// Guarda ou objeto interativo debaixo do cursor (raycast ao colisor, ou perto do ponto clicado no chão).
        /// Devolve o guarda; o objeto vem em "interactable" (só quando não há guarda).
        /// </summary>
        private static EnemyAI FindEnemyUnderCursor(Vector2 screenPos, Vector3 groundPoint, out Mission.Interactable interactable)
        {
            interactable = null;
            var cam = Camera.main;
            if (cam != null && Physics.Raycast(cam.ScreenPointToRay(screenPos), out var hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                var e = hit.collider.GetComponentInParent<EnemyAI>();
                if (e != null && !e.Health.IsDead) return e;
                var it = hit.collider.GetComponentInParent<Mission.Interactable>();
                if (it != null && it.Clickable) { interactable = it; return null; }
            }

            EnemyAI best = null;
            float bestDist = 1.4f; // tolerância para não ter de acertar em cheio
            foreach (var e in EnemyAI.All)
            {
                if (e == null || e.Health.IsDead) continue;
                Vector3 d = e.transform.position - groundPoint;
                d.y = 0f;
                if (d.magnitude < bestDist) { bestDist = d.magnitude; best = e; }
            }
            if (best == null) interactable = Mission.Interactable.Nearest(groundPoint, 1.3f);
            return best;
        }

        private static bool TryGetMouseGroundPoint(Vector2 screenPos, out Vector3 point)
        {
            point = Vector3.zero;
            var cam = Camera.main;
            if (cam == null) return false;
            Ray ray = cam.ScreenPointToRay(screenPos);
            var ground = new Plane(Vector3.up, Vector3.zero);
            if (!ground.Raycast(ray, out float enter)) return false;
            point = ray.GetPoint(enter);
            return true;
        }

        /// <summary>
        /// Calcula o caminho pelo NavMesh até ao ponto clicado.
        /// O NavMesh só cobre o chão livre (as caixas são obstáculos), por isso o destino é sempre
        /// projetado para o ponto alcançável mais próximo e o caminho contorna as caixas.
        /// </summary>
        public bool SetDestination(Vector3 point, bool fromClick = false)
        {
            var feedback = new PathFeedback { Requested = point, Reachable = point, Result = PathResult.Unreachable, Time = Time.unscaledTime, FromClick = fromClick };
            bool ok = NavMesh.SamplePosition(point, out var targetHit, 3f, NavMesh.AllAreas)
                      && NavMesh.SamplePosition(transform.position, out var selfHit, 2f, NavMesh.AllAreas)
                      && NavMesh.CalculatePath(selfHit.position, targetHit.position, NavMesh.AllAreas, _path)
                      && _path.status != NavMeshPathStatus.PathInvalid && _path.corners.Length >= 2;
            if (!ok)
            {
                LastPath = feedback; // destino fora do mapa / sem caminho possível
                return false;
            }

            // Válido, ou "interrompido": clicou dentro de um obstáculo ou o caminho não chega lá (porta fechada…)
            Vector3 end = _path.corners[_path.corners.Length - 1];
            bool partial = _path.status == NavMeshPathStatus.PathPartial || Flat(end - point).magnitude > 0.9f;
            feedback.Reachable = end;
            feedback.Result = partial ? PathResult.Partial : PathResult.Valid;
            LastPath = feedback;

            _corners = _path.corners;   // caminho parcial → termina no ponto alcançável mais próximo
            _cornerIndex = 1;
            _hasPath = true;
            _requestedDestination = point;
            _progressTimer = 0f;
            _lastProgressPos = transform.position;
            return true;
        }

        public void ClearPath()
        {
            _hasPath = false;
            MoveInput = Vector3.zero;
            _stuckRetries = 0;
        }

        /// <summary>
        /// Segue o caminho do NavMesh sem cortar cantos por dentro das caixas:
        ///  - avança para o canto seguinte assim que ele está em LINHA DE VISÃO NO NAVMESH
        ///    (o NavMesh já está "encolhido" pelo raio do jogador → a reta nunca roça um obstáculo);
        ///  - se o canto atual deixar de estar visível (empurrado por um tiro, investida do ataque…),
        ///    recalcula o caminho a partir da posição atual em vez de insistir contra a caixa.
        /// </summary>
        private void FollowPath()
        {
            if (!_hasPath) { MoveInput = Vector3.zero; return; }

            Vector3 pos = transform.position;
            _repairCooldown -= Time.deltaTime;

            // Chegou ao canto atual
            while (Flat(_corners[_cornerIndex] - pos).magnitude < CornerReachDistance)
            {
                _cornerIndex++;
                if (_cornerIndex >= _corners.Length) { ClearPath(); return; }
            }

            if (NavPosition(pos, out var from))
            {
                // Atalho seguro: o canto mais distante que já se vê em linha reta pelo NavMesh
                for (int i = _corners.Length - 1; i > _cornerIndex; i--)
                    if (!NavMesh.Raycast(from, _corners[i], out _, NavMesh.AllAreas)) { _cornerIndex = i; break; }

                // O canto atual ficou tapado (fomos desviados do caminho): novo caminho a partir daqui
                if (_repairCooldown <= 0f && NavMesh.Raycast(from, _corners[_cornerIndex], out _, NavMesh.AllAreas))
                {
                    _repairCooldown = 0.2f;
                    if (!SetDestination(_requestedDestination)) { ClearPath(); return; }
                }
            }

            Vector3 delta = Flat(_corners[_cornerIndex] - pos);
            MoveInput = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector3.zero;
            CheckStuck(pos);
        }

        /// <summary>Ponto do NavMesh mais próximo do jogador (a cápsula pode estar uns cm fora da margem).</summary>
        private static bool NavPosition(Vector3 pos, out Vector3 navPos)
        {
            if (NavMesh.SamplePosition(pos, out var hit, 1f, NavMesh.AllAreas)) { navPos = hit.position; return true; }
            navPos = pos;
            return false;
        }

        /// <summary>
        /// Se o jogador deixar de progredir (ex.: empurrado contra um obstáculo), recalcula o caminho
        /// uma vez a partir da posição atual; se continuar sem progredir, pára (sem insistir).
        /// </summary>
        private void CheckStuck(Vector3 pos)
        {
            if (!(StateMachine.CurrentState is PlayerMoveState)) { _progressTimer = 0f; _lastProgressPos = pos; return; }
            _progressTimer += Time.deltaTime;
            if (_progressTimer < StuckCheckInterval) return;

            float moved = Flat(pos - _lastProgressPos).magnitude;
            _progressTimer = 0f;
            _lastProgressPos = pos;
            if (moved >= moveSpeed * StuckCheckInterval * 0.25f) { _stuckRetries = 0; return; }

            // Sem progresso: 1.º recalcula o caminho; 2.º volta ao NavMesh e recalcula; depois desiste (sem insistir)
            _stuckRetries++;
            int retries = _stuckRetries;
            if (retries == 2 && NavPosition(pos, out var navPos) && Flat(navPos - pos).sqrMagnitude > 0.0004f)
            {
                Controller.Move(Flat(navPos - pos) * 1.05f);
            }
            if (retries > 2 || !SetDestination(_requestedDestination)) ClearPath();
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>
        /// Procura o guarda mais próximo que possa ser eliminado DAQUI:
        /// distância e linha livre (pela frente ou por trás; menos alcance se o guarda estiver em alerta)
        /// (as regras estão em EnemyAI.CanBeAssassinatedBy).
        /// </summary>
        private void FindAttackTarget(bool canAct)
        {
            AttackTarget = null;
            if (!canAct || Health.IsDead) return;
            float best = float.MaxValue;
            foreach (var enemy in EnemyAI.All)
            {
                if (enemy == null || enemy.Health.IsDead) continue;
                if (!enemy.CanBeAssassinatedBy(transform.position, killRange, 0f, out _)) continue;
                float dist = Vector3.Distance(enemy.transform.position, transform.position);
                if (dist < best) { best = dist; AttackTarget = enemy; }
            }
        }

        // ------------------------------------------------------------------ Condições

        private bool ConsumeHurt()
        {
            if (!_hurtPending) return false;
            _hurtPending = false;
            return true;
        }

        private void OnDamaged(float amount, Vector3 source)
        {
            LastHitSource = source;
            _hurtPending = true;
        }

        // ------------------------------------------------------------------ Ações usadas pelos estados

        /// <summary>Move o CharacterController com gravidade.</summary>
        public void Move(Vector3 horizontalVelocity, float deltaTime)
        {
            if (!Controller.enabled) return;
            _verticalVelocity = Controller.isGrounded ? -2f : _verticalVelocity + gravity * deltaTime;
            Vector3 velocity = horizontalVelocity + Vector3.up * _verticalVelocity;
            Controller.Move(velocity * deltaTime);
        }

        public void FaceDirection(Vector3 direction, float deltaTime)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f) return;
            Quaternion target = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, rotationSpeed * deltaTime);
        }

        public void SetBodyColor(Color color)
        {
            if (Animated) return; // modelo realista: o feedback é a animação, não pintar a roupa
            if (bodyRenderer != null) bodyRenderer.material.color = color;
        }

        public void ResetBodyColor() => SetBodyColor(_baseColor);

        /// <summary>Pisca enquanto está invulnerável depois de levar dano.</summary>
        private void UpdateBlink()
        {
            if (model == null) return;
            if (_modelRenderers == null) _modelRenderers = model.GetComponentsInChildren<Renderer>(true);
            bool blink = Health.IsInvulnerable && !Health.IsDead;
            bool visible = !blink || Mathf.Repeat(Time.time * 12f, 1f) > 0.5f;
            if (visible == _visible) return;
            _visible = visible;
            foreach (var r in _modelRenderers) r.enabled = visible;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, killRange);
            if (_hasPath)
            {
                Gizmos.color = Color.cyan;
                for (int i = _cornerIndex; i < _corners.Length; i++)
                    Gizmos.DrawLine(i == _cornerIndex ? transform.position : _corners[i - 1], _corners[i]);
            }
        }
    }
}
