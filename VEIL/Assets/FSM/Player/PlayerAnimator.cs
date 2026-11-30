using AulaFSM.Core;
using AulaFSM.Enemy;
using UnityEngine;

namespace AulaFSM.Player
{
    /// <summary>
    /// Liga a máquina de estados e o movimento REAL do jogador ao Animator do modelo 3D (Humanoid).
    /// Não mexe no movimento nem no pathfinding: só observa e anima o corpo.
    ///  - Speed: velocidade horizontal medida (posição/tempo) → Blend Trees Idle/Walk/Run e furtiva;
    ///    acelera depressa e cai logo a zero quando o jogador pára (o corpo não fica a "andar" parado);
    ///  - LocoScale: acelera a animação quando o jogador vai mais depressa do que o ciclo gravado (pés sem deslizar);
    ///  - Turn / Lean: rodar no sítio e inclinar o corpo para dentro das curvas (camada aditiva);
    ///  - Alert: postura de combate quando há guardas desconfiados, em combate ou muito perto;
    ///  - Crouch: postura furtiva perto de guardas que ainda não te detetaram;
    ///  - Fidget: pequenas variações de Idle (olhar à volta, ajustar a postura) quando está parado há algum tempo;
    ///  - eventos da FSM: Attack (+AttackBack), Interacting/InteractType, Hurt, Dead, StartMove/StopMove;
    ///  - viragens suaves: o modelo segue a rotação do jogador com um pequeno atraso amortecido
    ///    (o jogador continua a rodar à velocidade de jogo; só o corpo visível suaviza a mudança de direção);
    ///  - cabeça (IK): olha para o objeto com que interage ou para o guarda mais próximo à frente.
    /// Root motion desligado: o CharacterController manda na posição, o Animator só anima o corpo.
    /// Sem modelo animado (Resources/VEIL_PlayerCharacter), este componente não faz nada (personagem procedimental).
    /// </summary>
    public class PlayerAnimator : MonoBehaviour
    {
        public static readonly int SpeedHash = Animator.StringToHash("Speed");
        public static readonly int TurnHash = Animator.StringToHash("Turn");
        public static readonly int LocoScaleHash = Animator.StringToHash("LocoScale");
        public static readonly int CrouchHash = Animator.StringToHash("Crouch");
        public static readonly int AlertHash = Animator.StringToHash("Alert");
        public static readonly int LeanHash = Animator.StringToHash("Lean");
        public static readonly int InteractingHash = Animator.StringToHash("Interacting");
        public static readonly int InteractTypeHash = Animator.StringToHash("InteractType");
        public static readonly int AttackHash = Animator.StringToHash("Attack");
        public static readonly int AttackBackHash = Animator.StringToHash("AttackBack");
        public static readonly int HurtHash = Animator.StringToHash("Hurt");
        public static readonly int DeadHash = Animator.StringToHash("Dead");
        public static readonly int StartMoveHash = Animator.StringToHash("StartMove");
        public static readonly int StopMoveHash = Animator.StringToHash("StopMove");
        public static readonly int FidgetHash = Animator.StringToHash("Fidget");
        public static readonly int IdleVariantHash = Animator.StringToHash("IdleVariant");

        [Tooltip("Atraso das viragens do corpo visível (s). 0 = segue a rotação do jogador à letra.")]
        public float turnSmoothing = 0.055f;

        /// <summary>Só para testes automáticos: força a postura furtiva (1), normal (0) ou automática (-1).</summary>
        public static int QAForceCrouch = -1;

        private PlayerController _player;
        private Animator _anim;
        private CharacterRigInfo _rig;
        private Vector3 _lastPos;
        private float _lastYaw, _speed, _turn, _lean, _alert, _visualYaw, _yawVel;
        private float _idleTime, _nextFidget = 8f, _crouchHold, _lookWeight;
        private bool _wasMoving, _crouch, _hasParams;
        private IState _lastState;
        private Vector3 _lookTarget;

        /// <summary>Há um modelo animado ativo (os estados deixam de animar o corpo à mão).</summary>
        public bool Active => _anim != null && _anim.runtimeAnimatorController != null && _anim.isActiveAndEnabled;
        public Animator Animator => _anim;
        public float SmoothedSpeed => _speed;
        public bool Crouching => _crouch;
        public float AlertAmount => _alert;

        private void Start()
        {
            _player = GetComponent<PlayerController>();
            _anim = GetComponentInChildren<Animator>();
            _rig = GetComponentInChildren<CharacterRigInfo>();
            if (_anim == null) return;
            _anim.applyRootMotion = false;
            _anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _lastPos = transform.position;
            _lastYaw = _visualYaw = transform.eulerAngles.y;
            _hasParams = HasParameter(AlertHash);
            AttachKnifeToHand();
            if (_anim.isHuman) _anim.gameObject.AddComponent<PlayerLookIK>().Init(this);
        }

        private bool HasParameter(int hash)
        {
            foreach (var p in _anim.parameters) if (p.nameHash == hash) return true;
            return false;
        }

        /// <summary>A faca passa para a mão direita do esqueleto (segue a animação).</summary>
        private void AttachKnifeToHand()
        {
            if (!_anim.isHuman || _player.swordPivot == null) return;
            var hand = _anim.GetBoneTransform(HumanBodyBones.RightHand);
            var knife = _player.swordPivot.Find("Knife");
            if (hand == null || knife == null) return;
            knife.SetParent(hand, false);
            float handScale = Mathf.Max(0.001f, hand.lossyScale.x);
            if (_rig != null && _rig.hasKnifeGrip)
            {
                knife.localPosition = _rig.knifeLocalPosition;
                knife.localRotation = _rig.knifeLocalRotation;
                knife.localScale = Vector3.one * (_rig.knifeWorldScale / handScale);
                return;
            }
            // Modelo externo (Mixamo) sem pega calculada
            knife.localPosition = new Vector3(0.02f, 0.06f, 0.03f);
            knife.localRotation = Quaternion.Euler(0f, 90f, 90f);
            knife.localScale = Vector3.one * (0.9f / handScale);
        }

        private void LateUpdate()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var state = _player.StateMachine.CurrentState;
            bool dead = state is PlayerDeadState;

            // ---- Movimento real (não o pedido): velocidade medida; a intenção decide quando parar
            Vector3 delta = transform.position - _lastPos;
            delta.y = 0f;
            _lastPos = transform.position;
            float measured = delta.magnitude / dt;
            bool intendsToMove = state is PlayerMoveState && _player.HasMoveInput;
            if (!intendsToMove && measured < 0.4f) measured = 0f;
            float k = measured > _speed ? 20f : 32f;      // arranca depressa e trava ainda mais depressa
            _speed = Mathf.Lerp(_speed, measured, 1f - Mathf.Exp(-k * dt));
            if (_speed < 0.02f) _speed = 0f;

            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(_lastYaw, yaw) / dt;
            _lastYaw = yaw;
            _turn = Mathf.Lerp(_turn, Mathf.Clamp(yawRate / 360f, -1f, 1f), 1f - Mathf.Exp(-10f * dt));

            // ---- Viragem suave do corpo visível (o jogador já rodou; o corpo acompanha com um atraso curto)
            SmoothBodyYaw(yaw, state, dt);

            // ---- Postura: furtiva perto de guardas desprevenidos, combate quando há perigo
            UpdateStance(dt);
            float run = _rig != null ? _rig.runSpeed : 4.6f;
            float sneakMax = _rig != null && _rig.sneakRunSpeed > 0f ? _rig.sneakRunSpeed : (_rig != null ? _rig.crouchSpeed * 1.6f : 1.8f);
            float top = _crouch ? sneakMax : run;

            _anim.SetFloat(SpeedHash, Mathf.Min(_speed, top));
            _anim.SetFloat(TurnHash, _speed < 0.5f ? _turn : 0f, 0.1f, dt);
            _anim.SetFloat(LocoScaleHash, Mathf.Max(1f, _speed / Mathf.Max(0.1f, top)));
            _anim.SetBool(CrouchHash, _crouch);
            if (_hasParams)
            {
                float leanTarget = dead ? 0f : Mathf.Clamp(yawRate / 320f, -1f, 1f) * Mathf.Clamp01(_speed / 3f);
                _lean = Mathf.Lerp(_lean, leanTarget, 1f - Mathf.Exp(-(Mathf.Abs(leanTarget) > Mathf.Abs(_lean) ? 9f : 5f) * dt));
                _anim.SetFloat(LeanHash, _lean);
                _anim.SetFloat(AlertHash, _alert);
            }

            // ---- Começar / parar de correr (só na postura normal; as transições furtivas são diretas)
            bool moving = intendsToMove && _speed > 0.5f;
            if (moving != _wasMoving)
            {
                _anim.ResetTrigger(moving ? StopMoveHash : StartMoveHash);
                if (_rig != null && _rig.hasStartStop && !_crouch) _anim.SetTrigger(moving ? StartMoveHash : StopMoveHash);
            }
            if (_crouch) { _anim.ResetTrigger(StartMoveHash); _anim.ResetTrigger(StopMoveHash); }
            _wasMoving = moving;

            UpdateFidgets(state, dt);

            // ---- Eventos da máquina de estados
            if (state == _lastState) return;
            if (_lastState is PlayerInteractState) _anim.SetBool(InteractingHash, false);
            switch (state)
            {
                case PlayerAttackState attack:
                    _anim.SetBool(AttackBackHash, attack.FromBehind);
                    _anim.SetTrigger(AttackHash);
                    break;
                case PlayerInteractState interact:
                    _anim.SetInteger(InteractTypeHash, interact.Target != null ? interact.Target.AnimationType : 0);
                    _anim.SetBool(InteractingHash, true);
                    break;
                case PlayerHurtState _:
                    _anim.SetTrigger(HurtHash);
                    break;
                case PlayerDeadState _:
                    _anim.SetBool(DeadHash, true);
                    break;
            }
            _lastState = state;
        }

        private void SmoothBodyYaw(float yaw, IState state, float dt)
        {
            if (_player.model == null) return;
            float smoothTime = state is PlayerAttackState ? 0.02f : turnSmoothing;
            if (smoothTime <= 0f || state is PlayerDeadState) _visualYaw = yaw;
            else
            {
                // Amortecido e com velocidade angular máxima: o corpo visível nunca dá saltos, mesmo em viragens de 180°
                float maxSpeed = state is PlayerAttackState ? 2600f : 1500f;
                float smoothed = Mathf.SmoothDampAngle(_visualYaw, yaw, ref _yawVel, smoothTime, maxSpeed, dt);
                _visualYaw = Mathf.MoveTowardsAngle(_visualYaw, smoothed, maxSpeed * dt);
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, _visualYaw)) > 175f) _visualYaw = yaw;   // segurança (ex.: teletransporte)
            }
            _player.model.localRotation = Quaternion.Euler(0f, Mathf.DeltaAngle(yaw, _visualYaw), 0f);
        }

        private void UpdateStance(float dt)
        {
            float alertTarget = 0f;
            bool combat = false, nearUnaware = false;
            Vector3 me = transform.position;
            foreach (var e in EnemyAI.All)
            {
                if (e == null || e.Health.IsDead) continue;
                float d = (e.transform.position - me).magnitude;
                switch (e.CurrentAlert)
                {
                    case AlertLevel.Combate: combat = true; alertTarget = 1f; break;
                    case AlertLevel.Alerta: if (d < 16f) alertTarget = Mathf.Max(alertTarget, 0.9f); break;
                    case AlertLevel.Suspeito: if (d < 14f) alertTarget = Mathf.Max(alertTarget, 0.75f); break;
                    default:
                        if (d < 9f) nearUnaware = true;
                        if (d < 5f) alertTarget = Mathf.Max(alertTarget, 0.45f);
                        break;
                }
            }
            _alert = Mathf.MoveTowards(_alert, alertTarget, dt * (alertTarget > _alert ? 3f : 0.8f));

            bool wantCrouch = _rig != null && _rig.hasCrouch && nearUnaware && !combat;
            if (QAForceCrouch >= 0) wantCrouch = _rig != null && _rig.hasCrouch && QAForceCrouch == 1;
            // Pequena histerese: não alterna de postura a cada passo na fronteira dos 9 m
            if (wantCrouch != _crouch)
            {
                _crouchHold += dt;
                if (_crouchHold > 0.35f || QAForceCrouch >= 0) { _crouch = wantCrouch; _crouchHold = 0f; }
            }
            else _crouchHold = 0f;
        }

        private void UpdateFidgets(IState state, float dt)
        {
            bool calm = state is PlayerIdleState && _speed < 0.05f && !_crouch && _alert < 0.3f && _rig != null && _rig.hasFidgets;
            if (!calm) { _idleTime = 0f; _anim.ResetTrigger(FidgetHash); return; }
            _idleTime += dt;
            if (_idleTime < _nextFidget) return;
            _idleTime = 0f;
            _nextFidget = Random.Range(7f, 12f);
            _anim.SetInteger(IdleVariantHash, Random.Range(0, 2));
            _anim.SetTrigger(FidgetHash);
        }

        // ------------------------------------------------------------------ Pés presos ao chão (IK)
        private struct FootLock { public bool Locked; public Vector3 Pos; public float Weight, Floor; }
        private readonly FootLock[] _feet = { new FootLock { Floor = 99f }, new FootLock { Floor = 99f } };
        public int FootLocks { get; private set; }

        /// <summary>
        /// Enquanto um pé está apoiado (perto da altura mínima que a animação lhe dá), fica preso ao ponto do chão
        /// onde pousou; ao levantar, solta-se suavemente. Elimina o pequeno deslize que sobra do retargeting Humanoid.
        /// </summary>
        private void FootIK(Animator anim, AvatarIKGoal goal, ref FootLock f, bool allow, float dt)
        {
            Vector3 p = anim.GetIKPosition(goal);
            float h = p.y - transform.position.y;
            f.Floor = Mathf.Min(f.Floor + dt * 0.08f, h);   // estimativa do "chão" da animação (adapta-se a agachar)
            bool contact = allow && h < f.Floor + 0.022f;
            if (contact && !f.Locked) { f.Locked = true; f.Pos = p; FootLocks++; }
            Vector3 d = f.Pos - p; d.y = 0f;
            if (f.Locked && (!contact || d.magnitude > 0.28f)) f.Locked = false;
            f.Weight = Mathf.MoveTowards(f.Weight, f.Locked ? 1f : 0f, dt / (f.Locked ? 0.03f : 0.08f));
            anim.SetIKPositionWeight(goal, f.Weight);
            if (f.Weight > 0f) anim.SetIKPosition(goal, new Vector3(f.Pos.x, p.y, f.Pos.z));
        }

        // ------------------------------------------------------------------ Cabeça e pés (IK)
        /// <summary>Chamado pelo PlayerLookIK (no objeto do Animator) na passagem de IK.</summary>
        public void ApplyLookIK(Animator anim)
        {
            var state = _player.StateMachine.CurrentState;
            bool feetAllowed = (state is PlayerMoveState || state is PlayerIdleState) && _player.Controller.isGrounded;
            FootIK(anim, AvatarIKGoal.LeftFoot, ref _feet[0], feetAllowed, Time.deltaTime);
            FootIK(anim, AvatarIKGoal.RightFoot, ref _feet[1], feetAllowed, Time.deltaTime);
            bool has = false;
            if (state is PlayerDeadState) has = false;
            else if (state is PlayerInteractState interact && interact.Target != null)
            {
                _lookTarget = interact.Target.transform.position + Vector3.up * 1.0f;
                has = true;
            }
            else
            {
                float best = 9f;
                Vector3 fwd = _player.model != null ? _player.model.forward : transform.forward;
                foreach (var e in EnemyAI.All)
                {
                    if (e == null || e.Health.IsDead) continue;
                    Vector3 to = e.transform.position - transform.position;
                    to.y = 0f;
                    float d = to.magnitude;
                    if (d < best && Vector3.Angle(fwd, to) < 95f) { best = d; _lookTarget = e.transform.position + Vector3.up * 1.55f; has = true; }
                }
            }
            _lookWeight = Mathf.MoveTowards(_lookWeight, has ? 1f : 0f, Time.deltaTime * 2.5f);
            if (_lookWeight <= 0.001f) { anim.SetLookAtWeight(0f); return; }
            anim.SetLookAtPosition(_lookTarget);
            anim.SetLookAtWeight(0.85f * _lookWeight, 0.12f, 0.75f, 0f, 0.55f);
        }
    }

    /// <summary>Recebe o OnAnimatorIK do Animator (tem de estar no mesmo objeto) e passa-o ao PlayerAnimator.</summary>
    public class PlayerLookIK : MonoBehaviour
    {
        private PlayerAnimator _owner;
        private Animator _anim;

        public void Init(PlayerAnimator owner)
        {
            _owner = owner;
            _anim = GetComponent<Animator>();
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex == 0 && _owner != null && _anim != null) _owner.ApplyLookIK(_anim);
        }
    }
}
