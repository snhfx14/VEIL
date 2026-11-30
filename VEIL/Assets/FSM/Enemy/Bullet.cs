using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM.Enemy
{
    /// <summary>
    /// Bala disparada pelos guardas. Pára nas caixas e nos outros obstáculos sólidos; só fere o jogador
    /// se a linha de fogo entre o guarda e o jogador estiver livre.
    ///
    /// Proteções contra balas que "atravessam" caixas:
    ///  - a deteção é contínua (raycast do percurso de cada frame), por isso nunca salta por cima de um colisor;
    ///  - o cano recua se houver uma caixa encostada ao guarda (EnemyAI.MuzzlePosition), para a bala não nascer
    ///    já do outro lado do obstáculo (um raycast não deteta colisores dentro dos quais começa);
    ///  - "stopAt": obstáculo encontrado na verificação feita ANTES do disparo (inclui caixas baixas, abaixo da
    ///    altura da bala) — a bala acaba aí;
    ///  - ao chegar ao jogador volta a verificar a linha de fogo (o jogador pode ter-se escondido entretanto).
    /// </summary>
    public class Bullet : MonoBehaviour
    {
        private Vector3 _direction;
        private float _speed, _damage, _life = 2f;
        private Vector3 _origin;        // ombro do atirador (para a verificação da linha de fogo)
        private float _stopAt, _travelled;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private static readonly Color WoodChips = new Color(0.9f, 0.75f, 0.5f);

        public static void Spawn(Vector3 position, Vector3 direction, float speed, float damage, Vector3 shooterOrigin, float stopAt = float.MaxValue)
        {
            var go = Gfx.Part(PrimitiveType.Capsule, "Bullet", null, position, new Vector3(0.13f, 0.22f, 0.13f),
                new Color(1f, 0.85f, 0.25f), outline: false);
            go.transform.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(90f, 0f, 0f);
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var b = go.AddComponent<Bullet>();
            b._direction = direction;
            b._speed = speed;
            b._damage = damage;
            b._origin = shooterOrigin;
            b._stopAt = stopAt;
        }

        private void Update()
        {
            float step = _speed * Time.deltaTime;
            _life -= Time.deltaTime;

            // Obstáculo encontrado antes do disparo (ex.: caixa baixa por baixo da trajetória)
            bool reachesBlock = _travelled + step >= _stopAt;
            float scan = reachesBlock ? Mathf.Max(0f, _stopAt - _travelled) : step;

            int count = Physics.RaycastNonAlloc(transform.position, _direction, _hits, scan, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            int bestIndex = -1;
            for (int i = 0; i < count; i++)
            {
                if (EnemyAI.IsGuardCollider(_hits[i].collider)) continue;
                if (_hits[i].distance < best) { best = _hits[i].distance; bestIndex = i; }
            }

            if (bestIndex >= 0)
            {
                var hit = _hits[bestIndex];
                var player = hit.collider.GetComponentInParent<PlayerController>();
                // Dano só com a linha de fogo livre no momento do impacto
                if (player != null && !EnemyAI.IsShotBlocked(_origin, player, out _))
                    player.Health.TakeDamage(_damage, _origin); // o estado "Ferido" trata do sangue
                else
                    Gfx.Burst(hit.point, WoodChips, 5, 3f, 0.08f); // lascas do obstáculo
                Destroy(gameObject);
                return;
            }

            if (reachesBlock)
            {
                Gfx.Burst(transform.position + _direction * scan, WoodChips, 5, 3f, 0.08f);
                Destroy(gameObject);
                return;
            }

            transform.position += _direction * step;
            _travelled += step;
            if (_life <= 0f) Destroy(gameObject);
        }
    }
}
