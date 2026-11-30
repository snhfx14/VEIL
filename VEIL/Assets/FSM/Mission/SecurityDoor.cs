using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;
using UnityEngine.AI;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Porta de segurança de correr. Fechada é um obstáculo real: colisor físico + NavMeshObstacle
    /// a "recortar" o NavMesh (nem o jogador nem os guardas têm caminho por ela).
    /// Abre-se com o cartão de acesso certo (automaticamente ao chegar perto, ou clicando nela)
    /// ou a partir de um terminal. As portas com a mesma tag abrem-se juntas.
    /// Feedback: luz vermelha → verde, painéis a deslizar, som e "ACESSO AUTORIZADO".
    /// </summary>
    public class SecurityDoor : Interactable
    {
        public string RequiredKeycard = "";
        public bool IsOpen { get; private set; }

        private Transform _left, _right;
        private Renderer[] _lights;
        private Collider _collider;
        private NavMeshObstacle _obstacle;
        private float _openT = -1f;
        private float _deniedAt = -99f;

        public override ObjectiveType ObjectiveKind => ObjectiveType.OpenDoor;
        public override string Verb => "ABRIR";
        public override float HoldTime => 0.5f;
        public override int AnimationType => 3; // usar a porta / leitor de cartões
        public override Vector3 MarkerPoint => transform.position + Vector3.up * 2.9f;
        public override bool MarkerAvailable => !IsOpen;

        public override void Configure(PropDef def, string defaultLabel)
        {
            base.Configure(def, defaultLabel);
            RequiredKeycard = def != null ? def.keycard : "";
        }

        /// <summary>Texto curto do requisito (HUD/marcadores).</summary>
        public string Requirement => IsOpen ? "ABERTA" : string.IsNullOrEmpty(RequiredKeycard) ? "TRANCADA · TERMINAL" : $"CARTÃO {RequiredKeycard}";

        public bool PlayerCanOpen => !IsOpen && !string.IsNullOrEmpty(RequiredKeycard) && MissionManager.Instance != null && MissionManager.Instance.HasKeycard(RequiredKeycard);

        public override bool CanStart(PlayerController player, out string reason)
        {
            reason = null;
            if (IsOpen) return false;
            if (PlayerCanOpen) return true;
            reason = string.IsNullOrEmpty(RequiredKeycard) ? "TRANCADA — ABRE-SE NUM TERMINAL" : $"ACESSO NEGADO — REQUER CARTÃO {RequiredKeycard}";
            if (Time.time - _deniedAt > 1.2f)
            {
                _deniedAt = Time.time;
                Sfx.Play(Sfx.UiBack, 0.6f, 0.8f, 0f);
                Popups.Show(transform.position + Vector3.up * 2.6f, reason, new Color(1f, 0.35f, 0.3f), 22);
            }
            return false;
        }

        protected override void OnCompleted(PlayerController player) => Unlock(false);

        private void Update()
        {
            // Com o cartão, abre sozinha quando o jogador se aproxima
            if (!IsOpen && PlayerCanOpen)
            {
                var gm = GameManager.Instance;
                if (gm != null && gm.Player != null && gm.IsPlaying && FlatDistance(gm.Player.transform.position) < 2.4f) Unlock(false);
            }

            if (_openT < 0f) return;
            _openT = Mathf.Min(1f, _openT + Time.deltaTime / 0.8f);
            float k = 1f - Mathf.Pow(1f - _openT, 3f);
            _left.localPosition = new Vector3(-0.5f - 0.95f * k, 1.2f, 0f);
            _right.localPosition = new Vector3(0.5f + 0.95f * k, 1.2f, 0f);
            if (_openT >= 1f) _openT = -1f;
        }

        /// <summary>Abre a porta (e as outras com a mesma tag).</summary>
        public void Unlock(bool fromTerminal)
        {
            if (IsOpen) return;
            OpenThis();
            foreach (var it in All)
                if (it is SecurityDoor other && other != this && other.Tag == Tag && !other.IsOpen) other.OpenThis();
            Popups.Show(transform.position + Vector3.up * 2.6f, fromTerminal ? "PORTA DESBLOQUEADA" : "ACESSO AUTORIZADO", new Color(0.5f, 1f, 0.6f), 26);
            Sfx.Play(Sfx.UiConfirm, 0.8f, 0.75f, 0f);
            // quem já estava a caminho recalcula o percurso pela porta aberta
            var gm = GameManager.Instance;
            if (gm != null && gm.Player != null) gm.Player.RefreshPath();
        }

        private void OpenThis()
        {
            IsOpen = true;
            Completed = true;
            _openT = 0f;
            _collider.enabled = false;
            _obstacle.enabled = false;
            foreach (var l in _lights)
            {
                var m = l.material;
                m.color = new Color(0.35f, 1f, 0.5f);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.color);
            }
            Gfx.Burst(transform.position + Vector3.up * 2.3f, new Color(0.5f, 1f, 0.6f), 6, 2f, 0.06f);
            ReportObjective();
        }

        // ------------------------------------------------------------------ Construção
        /// <summary>Porta de 2 m de largura; "alongX" = a porta ocupa a largura no eixo X (passagem no eixo Z).</summary>
        public static SecurityDoor Create(Transform parent, Vector3 cell, PropDef def, bool alongX)
        {
            var root = new GameObject("Door");
            root.transform.SetParent(parent, false);
            root.transform.position = cell;
            root.transform.rotation = Quaternion.Euler(0f, alongX ? 0f : 90f, 0f);

            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.2f, 0f);
            col.size = new Vector3(2f, 2.4f, 0.4f);

            var obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0f, 1.2f, 0f);
            obstacle.size = new Vector3(2.1f, 2.4f, 0.5f);
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;

            Color frame = new Color(0.2f, 0.21f, 0.24f), panel = new Color(0.45f, 0.47f, 0.5f);
            Gfx.Part(PrimitiveType.Cube, "FrameTop", root.transform, new Vector3(0f, 2.45f, 0f), new Vector3(2.2f, 0.2f, 0.5f), frame);
            Gfx.Part(PrimitiveType.Cube, "FrameL", root.transform, new Vector3(-1.02f, 1.2f, 0f), new Vector3(0.16f, 2.4f, 0.5f), frame);
            Gfx.Part(PrimitiveType.Cube, "FrameR", root.transform, new Vector3(1.02f, 1.2f, 0f), new Vector3(0.16f, 2.4f, 0.5f), frame);
            var left = Gfx.Part(PrimitiveType.Cube, "PanelL", root.transform, new Vector3(-0.5f, 1.2f, 0f), new Vector3(0.98f, 2.3f, 0.18f), panel, texture: ProceduralTextures.Wall);
            var right = Gfx.Part(PrimitiveType.Cube, "PanelR", root.transform, new Vector3(0.5f, 1.2f, 0f), new Vector3(0.98f, 2.3f, 0.18f), panel, texture: ProceduralTextures.Wall);
            // faixas de aviso
            Gfx.Part(PrimitiveType.Cube, "StripeL", left.transform, new Vector3(0f, 0.15f, 0f), new Vector3(1.01f, 0.05f, 1.05f), new Color(0.95f, 0.7f, 0.15f), outline: false);
            Gfx.Part(PrimitiveType.Cube, "StripeR", right.transform, new Vector3(0f, 0.15f, 0f), new Vector3(1.01f, 0.05f, 1.05f), new Color(0.95f, 0.7f, 0.15f), outline: false);

            // luzes de estado (dos dois lados) + leitor de cartões
            var lights = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                float z = i == 0 ? 0.27f : -0.27f;
                var l = Gfx.Part(PrimitiveType.Cube, "StatusLight", root.transform, new Vector3(0f, 2.45f, z), new Vector3(1.6f, 0.06f, 0.03f), Color.white, outline: false);
                var r = l.GetComponent<Renderer>();
                r.material = Gfx.MakeGlow(new Color(1f, 0.2f, 0.15f));
                lights[i] = r;
                Gfx.Part(PrimitiveType.Cube, "Reader", root.transform, new Vector3(1.25f, 1.2f, z * 1.2f), new Vector3(0.14f, 0.26f, 0.06f), new Color(0.1f, 0.1f, 0.12f), outline: false);
            }

            var door = root.AddComponent<SecurityDoor>();
            door._left = left.transform;
            door._right = right.transform;
            door._lights = lights;
            door._collider = col;
            door._obstacle = obstacle;
            door.interactRadius = 2.1f;
            door.Configure(def, "PORTA");
            return door;
        }
    }
}
