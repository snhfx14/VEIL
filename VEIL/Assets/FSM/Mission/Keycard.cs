using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Cartão de acesso: guardado num sítio do mapa (K) ou transportado por um guarda (cai quando ele é eliminado).
    /// Apanha-se ao passar por cima. Abre as portas que pedem o mesmo cartão.
    /// </summary>
    public class Keycard : Interactable
    {
        public string KeycardId = "A";
        private Vector3 _base;
        private float _spawnTime;

        public override ObjectiveType ObjectiveKind => ObjectiveType.StealKeycard;
        public override bool NeedsInteraction => false;
        public override Vector3 MarkerPoint => transform.position + Vector3.up * 1.4f;

        public override void Configure(PropDef def, string defaultLabel)
        {
            base.Configure(def, defaultLabel);
            if (def != null && !string.IsNullOrEmpty(def.keycard)) KeycardId = def.keycard;
            Tag = KeycardId;
            if (def == null || string.IsNullOrEmpty(def.label)) Label = $"CARTÃO {KeycardId}";
        }

        private void Start()
        {
            _base = transform.position;
            _spawnTime = Time.time;
        }

        private void Update()
        {
            transform.position = _base + Vector3.up * (0.08f * Mathf.Sin(Time.time * 2.5f));
            transform.Rotate(0f, 80f * Time.deltaTime, 0f, Space.World);
            if (Completed) return;

            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || gm.Player == null || gm.Player.Health.IsDead) return;
            if (Time.time - _spawnTime < 0.4f) return; // deixa ver o cartão a cair
            if (FlatDistance(gm.Player.transform.position) <= 1.25f) Finish(gm.Player);
        }

        protected override void OnCompleted(PlayerController player)
        {
            MissionManager.Instance?.AddKeycard(KeycardId);
            Gfx.Burst(transform.position, new Color(1f, 0.75f, 0.25f), 10, 3.5f, 0.08f);
            Sfx.Play(Sfx.Pickup, 0.6f, 0.9f, 0f);
            Popups.Show(transform.position + Vector3.up * 1.2f, $"CARTÃO {KeycardId} OBTIDO", new Color(1f, 0.8f, 0.3f), 26);
            Destroy(gameObject);
        }

        /// <summary>Cartão caído de um guarda eliminado.</summary>
        public static Keycard Drop(Vector3 position, string id)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(position, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) position = hit.position;
            var card = Create(null, position, new PropDef("K", keycard: id));
            Popups.Show(position + Vector3.up * 1.6f, $"CARTÃO {id}", new Color(1f, 0.8f, 0.3f), 24);
            return card;
        }

        public static Keycard Create(Transform parent, Vector3 cell, PropDef def)
        {
            var root = new GameObject("Keycard");
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(cell.x, 0.55f, cell.z);
            Color amber = new Color(1f, 0.72f, 0.2f);
            var body = Gfx.Part(PrimitiveType.Cube, "Card", root.transform, Vector3.zero, new Vector3(0.42f, 0.03f, 0.28f), amber, outlineWidth: 0.015f);
            body.GetComponent<Renderer>().material = Gfx.MakeGlow(amber);
            Gfx.Part(PrimitiveType.Cube, "Chip", root.transform, new Vector3(-0.1f, 0.02f, 0.03f), new Vector3(0.1f, 0.01f, 0.08f), new Color(0.2f, 0.2f, 0.22f), outline: false);
            Gfx.Part(PrimitiveType.Cube, "Stripe", root.transform, new Vector3(0f, 0.02f, -0.09f), new Vector3(0.4f, 0.01f, 0.04f), new Color(0.1f, 0.1f, 0.12f), outline: false);
            var lightGo = new GameObject("Glow");
            lightGo.transform.SetParent(root.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = amber;
            light.range = 2.2f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;

            var card = root.AddComponent<Keycard>();
            card.interactRadius = 1.25f;
            card.Configure(def, "CARTÃO");
            return card;
        }
    }
}
