using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Saída de emergência. Fica bloqueada (anel cinzento) até todos os outros objetivos obrigatórios
    /// estarem concluídos; depois acende (anel e feixe de luz) e basta entrar nela para terminar a missão.
    /// </summary>
    public class ExtractionZone : Interactable
    {
        public float radius = 1.3f;
        private Transform _ring, _beam;
        private Renderer _ringR, _beamR;
        private Light _light;
        private bool _wasReady;

        public override ObjectiveType ObjectiveKind => ObjectiveType.Extract;
        public override bool NeedsInteraction => false;
        public override Vector3 MarkerPoint => transform.position + Vector3.up * 2.2f;
        public bool Ready => MissionManager.Instance != null && MissionManager.Instance.ExtractionReady;
        public override bool MarkerAvailable => Ready && !Completed;

        private void Update()
        {
            bool ready = Ready;
            if (ready && !_wasReady)
            {
                Popups.Show(transform.position + Vector3.up * 2f, "SAÍDA DESBLOQUEADA", new Color(0.5f, 1f, 0.6f), 28);
                Sfx.Play(Sfx.UiConfirm, 0.7f, 1.3f, 0f);
            }
            _wasReady = ready;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
            Color c = ready ? new Color(0.45f, 1f, 0.6f, 0.55f + 0.3f * pulse) : new Color(0.6f, 0.62f, 0.66f, 0.25f);
            SetColor(_ringR, c);
            SetColor(_beamR, ready ? new Color(0.45f, 1f, 0.6f, 0.12f + 0.08f * pulse) : new Color(0f, 0f, 0f, 0f));
            _ring.Rotate(0f, (ready ? 40f : 10f) * Time.deltaTime, 0f);
            if (_light != null) { _light.enabled = ready; _light.intensity = 2f + pulse; }

            if (!ready || Completed) return;
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || gm.Player == null || gm.Player.Health.IsDead) return;
            if (FlatDistance(gm.Player.transform.position) <= radius) Finish(gm.Player);
        }

        private static void SetColor(Renderer r, Color c)
        {
            if (r == null) return;
            var m = r.material;
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }

        protected override void OnCompleted(PlayerController player)
        {
            Popups.Show(transform.position + Vector3.up * 2f, "EXTRAÇÃO", new Color(0.5f, 1f, 0.6f), 34);
            ReportObjective();
        }

        public static ExtractionZone Create(Transform parent, Vector3 cell, PropDef def)
        {
            var root = new GameObject("Extraction");
            root.transform.SetParent(parent, false);
            root.transform.position = cell;

            // escotilha no chão (sem colisor)
            Gfx.Part(PrimitiveType.Cube, "Hatch", root.transform, new Vector3(0f, 0.015f, 0f), new Vector3(1.6f, 0.03f, 1.6f), new Color(0.14f, 0.15f, 0.17f), outline: false);
            for (int i = 0; i < 4; i++)
                Gfx.Part(PrimitiveType.Cube, "Stripe", root.transform, Quaternion.Euler(0f, i * 90f, 0f) * new Vector3(0f, 0.035f, 0.72f),
                    new Vector3(1.4f, 0.01f, 0.08f), new Color(0.95f, 0.7f, 0.15f), outline: false, euler: new Vector3(0f, i * 90f, 0f));

            var ring = new GameObject("Ring").transform;
            ring.SetParent(root.transform, false);
            ring.localPosition = new Vector3(0f, 0.05f, 0f);
            var mf = ring.gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = MeshUtil.Ring(1.15f, 1.25f, 48, 8);
            var ringR = ring.gameObject.AddComponent<MeshRenderer>();
            ringR.material = MeshUtil.FlatMaterial(new Color(0.6f, 0.62f, 0.66f, 0.25f));
            ringR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var beam = Gfx.Part(PrimitiveType.Cylinder, "Beam", root.transform, new Vector3(0f, 2f, 0f), new Vector3(2.3f, 2f, 2.3f), Color.white, outline: false);
            var beamR = beam.GetComponent<Renderer>();
            beamR.material = Gfx.MakeGlow(new Color(0.45f, 1f, 0.6f, 0f));
            beamR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.45f, 1f, 0.6f);
            light.range = 4f;
            light.shadows = LightShadows.None;
            light.enabled = false;

            var z = root.AddComponent<ExtractionZone>();
            z._ring = ring;
            z._ringR = ringR;
            z._beam = beam.transform;
            z._beamR = beamR;
            z._light = light;
            z.interactRadius = 1.3f;
            z.Configure(def, "SAÍDA");
            return z;
        }
    }
}
