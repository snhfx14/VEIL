using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Informação confidencial (pasta + portátil): o jogador tem de a encontrar e recolher (≈1,2 s parado).
    /// Pode revelar novos objetivos (ex.: "revealedBy" de outro objetivo).
    /// </summary>
    public class IntelItem : Interactable
    {
        private Light _glow;

        public override ObjectiveType ObjectiveKind => ObjectiveType.CollectIntel;
        public override string Verb => "RECOLHER";
        public override float HoldTime => 1.2f;
        public override int AnimationType => 1;
        public override Vector3 MarkerPoint => transform.position + Vector3.up * 1.8f;

        private void Update()
        {
            if (_glow != null && !Completed) _glow.intensity = 1.3f + 0.4f * Mathf.Sin(Time.time * 3f);
        }

        protected override void OnCompleted(PlayerController player)
        {
            Gfx.Burst(transform.position + Vector3.up * 0.6f, new Color(0.6f, 0.9f, 1f), 10, 3f, 0.07f);
            Sfx.Play(Sfx.Pickup, 0.6f, 0.8f, 0f);
            Popups.Show(transform.position + Vector3.up * 1.6f, "INFORMAÇÃO RECOLHIDA", new Color(0.6f, 0.9f, 1f), 26);
            ReportObjective();
            Destroy(gameObject, 0.05f);
        }

        public static IntelItem Create(Transform parent, Vector3 cell, PropDef def)
        {
            var root = new GameObject("Intel");
            root.transform.SetParent(parent, false);
            root.transform.position = cell;
            root.transform.rotation = Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f);

            // mala no chão + pasta aberta com folhas + portátil
            Color case_ = new Color(0.12f, 0.12f, 0.14f), paper = new Color(0.9f, 0.9f, 0.86f);
            Gfx.Part(PrimitiveType.Cube, "Case", root.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.7f, 0.24f, 0.5f), case_);
            Gfx.Part(PrimitiveType.Cube, "Handle", root.transform, new Vector3(0f, 0.27f, -0.2f), new Vector3(0.2f, 0.04f, 0.04f), new Color(0.3f, 0.3f, 0.32f), outline: false);
            Gfx.Part(PrimitiveType.Cube, "Folder", root.transform, new Vector3(0.05f, 0.255f, 0.02f), new Vector3(0.36f, 0.015f, 0.28f), new Color(0.85f, 0.65f, 0.25f), outline: false, euler: new Vector3(0f, 12f, 0f));
            Gfx.Part(PrimitiveType.Cube, "Paper", root.transform, new Vector3(0.07f, 0.265f, 0.03f), new Vector3(0.3f, 0.01f, 0.22f), paper, outline: false, euler: new Vector3(0f, 18f, 0f));
            var stamp = Gfx.Part(PrimitiveType.Cube, "Stamp", root.transform, new Vector3(0.12f, 0.272f, 0.08f), new Vector3(0.1f, 0.005f, 0.04f), Color.white, outline: false, euler: new Vector3(0f, 18f, 0f));
            stamp.GetComponent<Renderer>().material = Gfx.MakeGlow(new Color(0.95f, 0.3f, 0.25f));

            var lightGo = new GameObject("Glow");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.6f, 0.9f, 1f);
            light.range = 2.6f;
            light.shadows = LightShadows.None;

            var intel = root.AddComponent<IntelItem>();
            intel._glow = light;
            intel.interactRadius = 1.4f;
            intel.Configure(def, "INFORMAÇÃO");
            return intel;
        }
    }
}
