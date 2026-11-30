using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Terminal informático com minijogo de intrusão ("sincronização de sinal"):
    /// um cursor varre a barra de um lado para o outro; o jogador carrega em ESPAÇO (ou clica no painel)
    /// quando o cursor está dentro da janela de sinal. Cada acerto tranca um nó (3 nós = acesso).
    /// Cada nó fica mais difícil (janela menor, cursor mais rápido). Um erro faz ruído:
    /// os guardas próximos ouvem e vêm ver. Durante o hacking o jogador fica parado e vulnerável;
    /// se for atingido ou sair, a intrusão pára — os nós já trancados ficam guardados.
    /// Ao concluir aplica o efeito configurado (abrir portas, desligar câmaras, revelar objetivos…).
    /// </summary>
    public class HackTerminal : Interactable
    {
        public const int Nodes = 3;
        public float baseSpeed = 0.85f;      // larguras de barra por segundo
        public float baseWindow = 0.22f;     // largura da janela de sinal (0..1)
        public float noiseRadius = 8f;

        public EffectType effect;
        public string effectTarget = "";

        // Estado do minijogo (lido pelo HUD)
        public int Locked { get; private set; }
        public float Cursor { get; private set; }
        public float WindowCenter { get; private set; } = 0.7f;
        public float WindowWidth { get; private set; }
        public float LastHitTime { get; private set; } = -99f;
        public float LastMissTime { get; private set; } = -99f;

        private float _dir = 1f, _speed, _cooldownUntil;
        private Renderer _screen;
        private Light _glow;

        public override ObjectiveType ObjectiveKind => ObjectiveType.Hack;
        public override string Verb => "HACKEAR";
        public override int AnimationType => 0;

        /// <summary>Teclado de hacking (ESPAÇO) ou clique dentro do painel do minijogo.</summary>
        public static bool HackInputPressed()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame) return true;
            var m = Mouse.current;
            if (m == null || !m.leftButton.wasPressedThisFrame) return false;
            Vector2 p = m.position.ReadValue();
            return MissionHUD.HackPanelContains(new Vector2(p.x, Screen.height - p.y));
        }

        public override void Configure(PropDef def, string defaultLabel)
        {
            base.Configure(def, defaultLabel);
            if (def == null) return;
            effect = def.effect;
            effectTarget = def.effectTarget;
        }

        public override void Begin(PlayerController player)
        {
            base.Begin(player);
            _speed = baseSpeed * (1f + 0.14f * Locked);
            WindowWidth = baseWindow * Mathf.Pow(0.82f, Locked);
            if (Locked == 0) NewWindow();
            _cooldownUntil = Time.time + 0.25f;
            SetScreen(new Color(0.35f, 0.85f, 1f), 1.4f);
            Sfx.Play(Sfx.UiConfirm, 0.4f, 0.8f, 0f);
        }

        public override bool Tick(PlayerController player, float dt)
        {
            Cursor += _dir * _speed * dt;
            if (Cursor > 1f) { Cursor = 2f - Cursor; _dir = -1f; }
            if (Cursor < 0f) { Cursor = -Cursor; _dir = 1f; }
            Progress = Locked / (float)Nodes;

            if (Time.time >= _cooldownUntil && HackInputPressed())
            {
                _cooldownUntil = Time.time + 0.3f;
                if (Mathf.Abs(Cursor - WindowCenter) <= WindowWidth * 0.5f) Hit();
                else Miss();
            }
            if (Locked < Nodes) return false;
            Finish(player);
            return true;
        }

        private void Hit()
        {
            Locked++;
            LastHitTime = Time.unscaledTime;
            Sfx.Play(Sfx.Pickup, 0.45f, 1.2f + 0.15f * Locked, 0f);
            _speed *= 1.14f;
            WindowWidth *= 0.82f;
            NewWindow();
        }

        private void Miss()
        {
            LastMissTime = Time.unscaledTime;
            Sfx.Play(Sfx.Alert, 0.35f, 0.7f, 0f);
            _speed *= 1.05f;
            // o erro faz barulho: os guardas próximos vêm investigar
            MissionManager.Distraction(transform.position, noiseRadius);
            Popups.Show(transform.position + Vector3.up * 2.4f, "ERRO DE ACESSO", new Color(1f, 0.35f, 0.3f), 22);
        }

        private void NewWindow()
        {
            // longe da posição atual do cursor, para obrigar a esperar pela passagem seguinte
            float c;
            int guard = 0;
            do c = Random.Range(0.15f, 0.85f); while (Mathf.Abs(c - Cursor) < 0.3f && guard++ < 10);
            WindowCenter = c;
        }

        public override void Cancel()
        {
            base.Cancel();
            if (!Completed) SetScreen(new Color(1f, 0.6f, 0.2f), 0.9f);
        }

        protected override void OnCompleted(PlayerController player)
        {
            SetScreen(new Color(0.45f, 1f, 0.55f), 1.6f);
            Popups.Show(transform.position + Vector3.up * 2.4f, "ACESSO CONCEDIDO", new Color(0.55f, 1f, 0.6f), 26);
            ReportObjective();
            MissionManager.Instance?.ApplyEffect(effect, effectTarget, transform.position);
        }

        private void SetScreen(Color c, float intensity)
        {
            if (_screen != null)
            {
                var m = _screen.material;
                m.color = c;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            }
            if (_glow != null) { _glow.color = c; _glow.intensity = intensity; }
        }

        private void Update()
        {
            // ecrã a "respirar" enquanto não foi hackeado
            if (_glow != null && !InProgress && !Completed) _glow.intensity = 0.9f + 0.25f * Mathf.Sin(Time.time * 2f);
        }

        // ------------------------------------------------------------------ Construção (secretária + monitor)
        public static HackTerminal Create(Transform parent, Vector3 cell, PropDef def, Vector3 facing)
        {
            var root = new GameObject("Terminal");
            root.transform.SetParent(parent, false);
            root.transform.position = cell;
            root.transform.rotation = Quaternion.LookRotation(facing);

            // colisor físico (entra no NavMesh como obstáculo)
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.55f, 0f);
            col.size = new Vector3(1.5f, 1.1f, 0.8f);

            Color desk = new Color(0.16f, 0.17f, 0.2f), metal = new Color(0.32f, 0.34f, 0.38f);
            Gfx.Part(PrimitiveType.Cube, "Desk", root.transform, new Vector3(0f, 0.72f, 0f), new Vector3(1.5f, 0.08f, 0.8f), desk);
            Gfx.Part(PrimitiveType.Cube, "LegL", root.transform, new Vector3(-0.68f, 0.36f, 0f), new Vector3(0.08f, 0.72f, 0.7f), metal, outline: false);
            Gfx.Part(PrimitiveType.Cube, "LegR", root.transform, new Vector3(0.68f, 0.36f, 0f), new Vector3(0.08f, 0.72f, 0.7f), metal, outline: false);
            Gfx.Part(PrimitiveType.Cube, "Tower", root.transform, new Vector3(0.5f, 0.32f, 0.05f), new Vector3(0.22f, 0.5f, 0.5f), new Color(0.1f, 0.1f, 0.12f));
            Gfx.Part(PrimitiveType.Cube, "Monitor", root.transform, new Vector3(0f, 1.1f, 0.18f), new Vector3(0.9f, 0.55f, 0.06f), new Color(0.08f, 0.08f, 0.1f));
            Gfx.Part(PrimitiveType.Cube, "Stand", root.transform, new Vector3(0f, 0.86f, 0.2f), new Vector3(0.08f, 0.22f, 0.08f), metal, outline: false);
            Gfx.Part(PrimitiveType.Cube, "Keyboard", root.transform, new Vector3(0f, 0.78f, -0.18f), new Vector3(0.6f, 0.03f, 0.18f), new Color(0.12f, 0.12f, 0.14f), outline: false);

            var screen = Gfx.Part(PrimitiveType.Cube, "Screen", root.transform, new Vector3(0f, 1.1f, 0.145f), new Vector3(0.82f, 0.47f, 0.01f), Color.white, outline: false);
            var r = screen.GetComponent<Renderer>();
            r.material = Gfx.MakeGlow(new Color(0.35f, 0.85f, 1f));
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var lightGo = new GameObject("ScreenLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.2f, -0.6f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 3.2f;
            light.intensity = 1f;
            light.color = new Color(0.35f, 0.85f, 1f);
            light.shadows = LightShadows.None;

            var t = root.AddComponent<HackTerminal>();
            t._screen = r;
            t._glow = light;
            t.interactRadius = 1.75f;
            t.Configure(def, "TERMINAL");
            return t;
        }
    }
}
