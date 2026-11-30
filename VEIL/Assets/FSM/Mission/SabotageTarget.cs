using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Equipamento que pode ser sabotado (gerador, antena de comunicações, servidor): ≈2,4 s parado junto dele.
    /// Toda a sabotagem faz barulho (os guardas próximos vêm investigar) e deixa consequências visíveis
    /// (faíscas, luz apagada, fumo). O efeito configurado muda o nível: blackout, rádio cortado…
    /// </summary>
    public class SabotageTarget : Interactable
    {
        public enum Look { Generator, Antenna, Server }

        public EffectType effect;
        public string effectTarget = "";
        public float noiseRadius = 10f;
        public Look look;

        private Light _status;
        private Renderer[] _leds;
        private float _sparkTimer;

        public override ObjectiveType ObjectiveKind => ObjectiveType.Sabotage;
        public override string Verb => "SABOTAR";
        public override float HoldTime => 2.4f;
        public override int AnimationType => 2;
        public override Vector3 MarkerPoint => transform.position + Vector3.up * (look == Look.Antenna ? 3.4f : 2.4f);

        public override void Configure(PropDef def, string defaultLabel)
        {
            base.Configure(def, defaultLabel);
            if (def == null) return;
            effect = def.effect;
            effectTarget = def.effectTarget;
        }

        private void Update()
        {
            if (!Completed)
            {
                if (_status != null) _status.intensity = 1f + 0.3f * Mathf.Sin(Time.time * (InProgress ? 18f : 3f));
                return;
            }
            // consequência: faíscas ocasionais
            _sparkTimer -= Time.deltaTime;
            if (_sparkTimer <= 0f)
            {
                _sparkTimer = Random.Range(0.6f, 1.8f);
                Gfx.Burst(transform.position + Vector3.up * Random.Range(0.6f, 1.4f), new Color(1f, 0.8f, 0.35f), 4, 3f, 0.05f);
            }
        }

        protected override void OnCompleted(PlayerController player)
        {
            Gfx.Burst(transform.position + Vector3.up * 1f, new Color(1f, 0.75f, 0.3f), 18, 6f, 0.1f);
            Gfx.Flash(transform.position + Vector3.up * 1.2f, new Color(1f, 0.7f, 0.3f), 9f, 7f, 0.35f);
            Sfx.Play(Sfx.Gun, 0.5f, 0.55f, 0f);
            CameraFollow.Shake(0.2f, 0.12f);
            if (_status != null) _status.enabled = false;
            if (_leds != null)
                foreach (var l in _leds)
                {
                    var m = l.material;
                    m.color = new Color(0.08f, 0.08f, 0.08f);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.color);
                }
            Popups.Show(transform.position + Vector3.up * 2.4f, "SABOTADO", new Color(1f, 0.75f, 0.3f), 28);
            MissionManager.Distraction(transform.position, noiseRadius); // o estrondo atrai os guardas
            ReportObjective();
            MissionManager.Instance?.ApplyEffect(effect, effectTarget, transform.position);
        }

        // ------------------------------------------------------------------ Construção
        public static SabotageTarget Create(Transform parent, Vector3 cell, PropDef def)
        {
            var root = new GameObject("Equipment");
            root.transform.SetParent(parent, false);
            root.transform.position = cell;

            var look = def != null && def.effect == EffectType.JamRadio ? Look.Antenna
                     : def != null && def.effect == EffectType.Blackout ? Look.Generator : Look.Server;

            var col = root.AddComponent<BoxCollider>();
            Color body = new Color(0.22f, 0.25f, 0.2f), dark = new Color(0.1f, 0.1f, 0.12f), warn = new Color(0.95f, 0.7f, 0.15f);
            var leds = new System.Collections.Generic.List<Renderer>();
            Renderer Led(Transform p, Vector3 pos, Color c)
            {
                var led = Gfx.Part(PrimitiveType.Cube, "Led", p, pos, new Vector3(0.08f, 0.05f, 0.02f), Color.white, outline: false);
                var r = led.GetComponent<Renderer>();
                r.material = Gfx.MakeGlow(c);
                leds.Add(r);
                return r;
            }

            switch (look)
            {
                case Look.Generator:
                    col.center = new Vector3(0f, 0.65f, 0f);
                    col.size = new Vector3(1.5f, 1.3f, 1f);
                    Gfx.Part(PrimitiveType.Cube, "Body", root.transform, new Vector3(0f, 0.6f, 0f), new Vector3(1.5f, 1.1f, 0.95f), body);
                    Gfx.Part(PrimitiveType.Cube, "Top", root.transform, new Vector3(0f, 1.2f, 0f), new Vector3(1.3f, 0.12f, 0.8f), dark);
                    for (int i = 0; i < 5; i++)
                        Gfx.Part(PrimitiveType.Cube, "Vent", root.transform, new Vector3(-0.4f + i * 0.2f, 0.7f, 0.48f), new Vector3(0.1f, 0.6f, 0.02f), dark, outline: false);
                    Gfx.Part(PrimitiveType.Cube, "Warning", root.transform, new Vector3(0f, 0.2f, 0.48f), new Vector3(1.45f, 0.1f, 0.02f), warn, outline: false);
                    Gfx.Part(PrimitiveType.Cylinder, "Cable", root.transform, new Vector3(0.9f, 0.08f, 0f), new Vector3(0.1f, 0.4f, 0.1f), dark, euler: new Vector3(0f, 0f, 90f), outline: false);
                    Led(root.transform, new Vector3(0.55f, 1f, 0.48f), new Color(0.4f, 1f, 0.5f));
                    Led(root.transform, new Vector3(0.4f, 1f, 0.48f), new Color(1f, 0.7f, 0.2f));
                    break;
                case Look.Antenna:
                    col.center = new Vector3(0f, 0.6f, 0f);
                    col.size = new Vector3(1f, 1.2f, 1f);
                    Gfx.Part(PrimitiveType.Cube, "Cabinet", root.transform, new Vector3(0f, 0.55f, 0f), new Vector3(0.95f, 1.1f, 0.7f), new Color(0.3f, 0.32f, 0.36f));
                    Gfx.Part(PrimitiveType.Cylinder, "Mast", root.transform, new Vector3(0f, 2f, 0f), new Vector3(0.08f, 0.9f, 0.08f), dark);
                    Gfx.Part(PrimitiveType.Cylinder, "Dish", root.transform, new Vector3(0f, 2.5f, 0.15f), new Vector3(0.6f, 0.05f, 0.6f), new Color(0.85f, 0.86f, 0.88f), euler: new Vector3(70f, 0f, 0f));
                    Led(root.transform, new Vector3(0.25f, 0.9f, 0.36f), new Color(0.4f, 1f, 0.5f));
                    Led(root.transform, new Vector3(0.1f, 0.9f, 0.36f), new Color(0.4f, 0.8f, 1f));
                    break;
                default:
                    col.center = new Vector3(0f, 1f, 0f);
                    col.size = new Vector3(0.9f, 2f, 0.9f);
                    Gfx.Part(PrimitiveType.Cube, "Rack", root.transform, new Vector3(0f, 1f, 0f), new Vector3(0.85f, 2f, 0.85f), dark);
                    for (int i = 0; i < 6; i++)
                    {
                        Gfx.Part(PrimitiveType.Cube, "Unit", root.transform, new Vector3(0f, 0.35f + i * 0.28f, 0.43f), new Vector3(0.75f, 0.2f, 0.02f), new Color(0.2f, 0.21f, 0.24f), outline: false);
                        Led(root.transform, new Vector3(0.28f, 0.35f + i * 0.28f, 0.445f), i % 2 == 0 ? new Color(0.4f, 1f, 0.5f) : new Color(0.4f, 0.8f, 1f));
                    }
                    break;
            }

            var lightGo = new GameObject("StatusLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.4f, 0.7f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 2.5f;
            light.color = new Color(0.5f, 1f, 0.6f);
            light.shadows = LightShadows.None;

            var s = root.AddComponent<SabotageTarget>();
            s.look = look;
            s._status = light;
            s._leds = leds.ToArray();
            s.interactRadius = 1.8f;
            s.Configure(def, look == Look.Generator ? "GERADOR" : look == Look.Antenna ? "ANTENA" : "SERVIDOR");
            return s;
        }
    }
}
