using UnityEngine;
using UnityEngine.AI;

namespace AulaFSM.Enemy
{
    /// <summary>
    /// Liga o Animator do guarda (Resources/VEIL_Guard.controller, gerado por GuardAnimationBuilder) ao movimento REAL:
    ///  - Speed: velocidade horizontal medida (NavMeshAgent.velocity / deslocamento), normalizada pela escala do modelo
    ///    → a Blend Tree escolhe Idle / Walk / Run e o ritmo dos passos acompanha o deslocamento (sem pés a deslizar);
    ///  - Turn: velocidade de rotação quando está (quase) parado → passos de rodar no sítio;
    ///  - LocoScale: acelera os ciclos acima da velocidade nativa da corrida.
    /// O Animator não tem root motion: quem move o guarda continua a ser o NavMeshAgent (e a FSM decide para onde).
    /// </summary>
    // Nota: sem [RequireComponent(typeof(EnemyAI))] — o Unity criaria um segundo EnemyAI (e Health) se este componente
    // fosse adicionado antes do EnemyAI do guarda. Attach() deve ser chamado DEPOIS de o EnemyAI existir.
    public class GuardAnimator : MonoBehaviour
    {
        public const string ControllerResource = "VEIL_Guard";

        /// <summary>Velocidades a que os ciclos foram construídos (modelo à escala 1). Partilhadas com o GuardAnimationBuilder.</summary>
        public const float NativeWalkSpeed = 2.2f;
        public const float NativeRunSpeed = 5.0f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int TurnHash = Animator.StringToHash("Turn");
        private static readonly int LocoScaleHash = Animator.StringToHash("LocoScale");

        public Animator Animator { get; private set; }
        /// <summary>Velocidade real suavizada (m/s, mundo) — usada também pelos testes automáticos.</summary>
        public float MeasuredSpeed { get; private set; }

        private EnemyAI _ai;
        private NavMeshAgent _agent;
        private float _modelScale = 1f;
        private Vector3 _lastPos;
        private float _lastYaw, _turn;
        private bool _frozen;

        /// <summary>Cria o Animator no modelo do guarda (se o controller existir) e este componente.</summary>
        public static GuardAnimator Attach(GameObject guardRoot, Transform model)
        {
            var controller = Resources.Load<RuntimeAnimatorController>(ControllerResource);
            if (controller == null || model == null) return null;
            var anim = model.gameObject.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;   // o NavMeshAgent manda na posição
            // Sempre animado (como o jogador): com "Cull" o Animator parava quando o guarda saía do ecrã
            // e voltava com a pose errada; são poucos guardas por nível, o custo é desprezável
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return guardRoot.AddComponent<GuardAnimator>();
        }

        private void Start()
        {
            _ai = GetComponent<EnemyAI>();
            if (_ai == null) { enabled = false; return; }
            _agent = GetComponent<NavMeshAgent>();
            var model = transform.Find("Model");
            if (model != null)
            {
                Animator = model.GetComponent<Animator>();
                _modelScale = Mathf.Max(0.1f, model.localScale.x);
            }
            _lastPos = transform.position;
            _lastYaw = transform.eulerAngles.y;
            // Cada guarda começa num ponto diferente do ciclo (não andam todos em sincronia).
            // Desvio derivado do ID do objeto: não consome o gerador aleatório global do jogo.
            if (Animator != null) Animator.Update(Mathf.Repeat(GetInstanceID() * 0.6180339f, 1f) * 2f);
        }

        private void Update()
        {
            if (Animator == null || _frozen) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_ai.Health.IsDead)
            {
                // Morto: congela a pose (a queda é feita pelo EnemyDeadState)
                Animator.SetFloat(SpeedHash, 0f);
                Animator.speed = 0f;
                _frozen = true;
                return;
            }

            // Velocidade real: a do agente quando está a navegar, senão o deslocamento medido (empurrões, investidas)
            Vector3 delta = transform.position - _lastPos;
            delta.y = 0f;
            _lastPos = transform.position;
            float measured = delta.magnitude / dt;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                Vector3 v = _agent.velocity;
                v.y = 0f;
                measured = Mathf.Max(v.magnitude, measured * 0.5f);
            }
            float k = measured > MeasuredSpeed ? 12f : 18f;
            MeasuredSpeed = Mathf.Lerp(MeasuredSpeed, measured, 1f - Mathf.Exp(-k * dt));
            if (MeasuredSpeed < 0.03f) MeasuredSpeed = 0f;

            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(_lastYaw, yaw) / dt;
            _lastYaw = yaw;

            // Normalizado para o modelo à escala 1 (um guarda pesado, maior, dá passos maiores)
            float speed = MeasuredSpeed / _modelScale;
            bool turningInPlace = speed < 0.5f && Mathf.Abs(yawRate) > 25f;
            _turn = Mathf.Lerp(_turn, turningInPlace ? Mathf.Clamp(yawRate / 180f, -1f, 1f) : 0f, 1f - Mathf.Exp(-10f * dt));

            Animator.SetFloat(SpeedHash, Mathf.Min(speed, NativeRunSpeed), 0.06f, dt);
            Animator.SetFloat(TurnHash, _turn);
            Animator.SetFloat(LocoScaleHash, Mathf.Max(1f, speed / NativeRunSpeed));
        }
    }
}
