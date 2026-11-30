using AulaFSM.Player;
using UnityEngine;

namespace AulaFSM
{
    /// <summary>
    /// Diamante recolhível: lógica de recolha (raio horizontal, contagem no GameManager e objetivos da missão).
    /// O aspeto e as animações (flutuar, rodar, brilho, recolha) estão no GemVisual do mesmo objeto.
    /// </summary>
    public class Crystal : MonoBehaviour
    {
        public float pickupRadius = 1.2f;
        private PlayerController _player;

        private void Start() => _player = FindFirstObjectByType<PlayerController>();

        private void Update()
        {
            if (_player == null || _player.Health.IsDead) return;
            if (GameManager.Instance != null && !GameManager.Instance.IsPlaying) return;

            Vector3 d = _player.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude > pickupRadius) return;

            GameManager.Instance?.CollectCrystal();
            Mission.MissionManager.Instance?.OnGemCollected();
            Visuals.Sfx.Play(Visuals.Sfx.Pickup, 0.6f);
            Visuals.Popups.Show(transform.position + Vector3.up * 1.2f, "+1", new Color(0.4f, 1f, 1f), 32);
            GetComponent<Visuals.GemVisual>()?.PlayCollect(_player.transform);
            Destroy(gameObject);
        }
    }
}
