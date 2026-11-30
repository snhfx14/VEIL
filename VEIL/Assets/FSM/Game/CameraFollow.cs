using UnityEngine;

namespace AulaFSM
{
    /// <summary>
    /// Câmara de cima a seguir o jogador, com "screen shake".
    /// No menu principal faz um varrimento lento sobre o nível, como uma câmara de vigilância
    /// (fundo do menu); ao começar o nível desliza suavemente até ao jogador.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        public Transform target;
        public Vector3 offset = new Vector3(0f, 17f, -11f);
        public float smooth = 6f;
        [Tooltip("Meia largura/profundidade do nível (para o varrimento no menu).")]
        public Vector2 levelExtents = new Vector2(16f, 16f);

        private static float _shakeTime, _shakeStrength, _punch;

        /// <summary>Zoom rápido (0.1 = aproxima 10%).</summary>
        public static void Punch(float amount) => _punch = Mathf.Max(_punch, amount);
        private Vector3 _basePos;

        public static void Shake(float duration, float strength)
        {
            _shakeTime = Mathf.Max(_shakeTime, duration);
            _shakeStrength = Mathf.Max(_shakeStrength, strength);
        }

        private void Start()
        {
            _basePos = InMenu ? MenuSweepPoint() : target != null ? ClampToLevel(target.position) + offset : transform.position;
        }

        private static bool InMenu => GameManager.Instance != null && GameManager.Instance.StateMachine.CurrentState is GameMenuState;

        /// <summary>Percurso lento (Lissajous) sobre o nível, um pouco mais alto do que em jogo.</summary>
        private Vector3 MenuSweepPoint()
        {
            float t = Time.unscaledTime;
            var p = new Vector3(Mathf.Sin(t * 0.045f) * levelExtents.x * 0.45f, 0f, Mathf.Sin(t * 0.031f + 1.1f) * levelExtents.y * 0.35f);
            return p + offset * 1.12f;
        }

        /// <summary>
        /// Mantém o ponto seguido dentro do nível (com margem do tamanho da vista): perto das paredes exteriores
        /// a câmara pára e o jogador aproxima-se da margem do ecrã, em vez de mostrar o vazio fora do mapa.
        /// </summary>
        private Vector3 ClampToLevel(Vector3 p)
        {
            float mx = Mathf.Min(levelExtents.x, 14f), mz = Mathf.Min(levelExtents.y, 6.5f);
            p.x = Mathf.Clamp(p.x, -levelExtents.x + mx, levelExtents.x - mx);
            p.z = Mathf.Clamp(p.z, -levelExtents.y + mz, levelExtents.y - mz);
            return p;
        }

        private void LateUpdate()
        {
            float follow = InMenu ? 1.2f : smooth;
            Vector3 desired = InMenu ? MenuSweepPoint() : target != null ? ClampToLevel(target.position) + offset : _basePos;
            _basePos = Vector3.Lerp(_basePos, desired, 1f - Mathf.Exp(-follow * Time.unscaledDeltaTime));

            Vector3 shake = Vector3.zero;
            if (_shakeTime > 0f)
            {
                _shakeTime -= Time.unscaledDeltaTime;
                shake = Random.insideUnitSphere * _shakeStrength;
                if (_shakeTime <= 0f) _shakeStrength = 0f;
            }

            // "Punch": aproxima a câmara por um instante no impacto e volta suavemente
            _punch = Mathf.MoveTowards(_punch, 0f, Time.unscaledDeltaTime * 0.6f);
            transform.position = _basePos + shake - offset * _punch;
            transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
        }
    }
}
