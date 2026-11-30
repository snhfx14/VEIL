using System.Collections.Generic;
using AulaFSM.Enemy;
using AulaFSM.Player;
using AulaFSM.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AulaFSM
{
    /// <summary>
    /// HUD durante o jogo (com a mesma identidade visual dos menus) + visualização das máquinas de estados:
    ///  - barra superior: operação, vida, diamantes, alvos e alerta da zona;
    ///  - label com o estado atual por cima de cada personagem e medidor de deteção dos guardas;
    ///  - painel com o estado atual, tempo no estado e histórico de transições (F1 liga/desliga).
    /// O HUD não é clicável: nunca interfere com os cliques de movimento do jogador.
    /// </summary>
    public class DebugHUD : MonoBehaviour
    {
        private readonly List<IStateMachineOwner> _owners = new List<IStateMachineOwner>();

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame) GameSettings.SetFsmPanel(!GameSettings.ShowFsmPanel);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var gm = GameManager.Instance;
            if (gm == null || gm.StateMachine.CurrentState == null) return;

            var state = gm.StateMachine.CurrentState;
            bool inGame = state is GamePlayingState || state is GameReadyState;
            if (!inGame) return; // nos ecrãs de menu só o MenuUI desenha

            Ui.BeginFrame();
            CollectOwners(gm.Player);
            DrawWorldLabels();
            DrawPopups();
            float k = state is GameReadyState ? Ui.EaseOut((gm.StateMachine.TimeInState - (gm.ReadyDuration - 0.6f)) / 0.6f) : 1f;
            if (k > 0f) DrawPlayerHUD(gm, k);
            if (GameSettings.ShowFsmPanel && state is GamePlayingState) DrawDebugPanel();
        }

        private void CollectOwners(PlayerController player)
        {
            _owners.Clear();
            if (GameManager.Instance != null) _owners.Add(GameManager.Instance);
            if (player != null) _owners.Add(player);
            foreach (var e in EnemyAI.All)
                if (e != null && e.StateMachine != null) _owners.Add(e);
        }

        // --------------------------------------------------------------- Labels por cima das personagens
        private void DrawWorldLabels()
        {
            var cam = Camera.main;
            if (cam == null) return;

            foreach (var owner in _owners)
            {
                if (owner is GameManager) continue;
                var st = owner.StateMachine.CurrentState;
                if (st == null) continue;

                Vector3 screen = cam.WorldToScreenPoint(owner.transform.position + Vector3.up * 2.4f);
                if (screen.z < 0) continue;
                float x = screen.x / Ui.S, y = (Screen.height - screen.y) / Ui.S;
                var r = new Rect(x - 110f, y - 16f, 220f, 22f);
                Ui.Text(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), st.Name, 16f, new Color(0, 0, 0, 0.85f), Ui.Font.Display, TextAnchor.MiddleCenter, 1f);
                Ui.Text(r, st.Name, 16f, st.DebugColor, Ui.Font.Display, TextAnchor.MiddleCenter, 1f);

                // Medidor de consciência do guarda (enche à medida que te vê)
                if (owner is EnemyAI enemy && !enemy.Health.IsDead && enemy.Awareness > 0.01f)
                {
                    var bar = new Rect(x - 34f, y + 9f, 68f, 6f);
                    Ui.Fill(bar, new Color(0, 0, 0, 0.75f));
                    Ui.Fill(new Rect(bar.x + 1f, bar.y + 1f, (bar.width - 2f) * enemy.Awareness, bar.height - 2f),
                        Color.Lerp(Ui.Warn, Ui.Accent, enemy.Awareness));
                }

                if (owner is PlayerController p)
                {
                    var bar = new Rect(x - 30f, y + 9f, 60f, 5f);
                    Ui.Fill(bar, new Color(0, 0, 0, 0.7f));
                    Ui.Fill(new Rect(bar.x + 1f, bar.y + 1f, (bar.width - 2f) * p.Health.Normalized, bar.height - 2f),
                        p.Health.Normalized > 0.3f ? Ui.TextMain : Ui.Accent);
                }
            }
        }

        // --------------------------------------------------------------- Textos flutuantes
        private static void DrawPopups()
        {
            var cam = Camera.main;
            var list = Visuals.Popups.Active;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var p = list[i];
                float age = Time.unscaledTime - p.Born;
                if (age > Visuals.Popups.Life || cam == null) { list.RemoveAt(i); continue; }
                float k = age / Visuals.Popups.Life;

                Vector3 sp = cam.WorldToScreenPoint(p.Position + Vector3.up * (k * 1.2f));
                if (sp.z < 0) continue;
                float pop = k < 0.12f ? Mathf.Lerp(0.4f, 1.2f, k / 0.12f) : Mathf.Lerp(1.2f, 1f, Mathf.Clamp01((k - 0.12f) / 0.15f));
                float size = p.Size * pop;
                Ui.Alpha = 1f - Mathf.Clamp01((k - 0.7f) / 0.3f);
                var r = new Rect(sp.x / Ui.S - 200f, (Screen.height - sp.y) / Ui.S - 30f, 400f, 60f);
                Ui.Text(new Rect(r.x + 2f, r.y + 2.5f, r.width, r.height), p.Text, size, new Color(0, 0, 0, 0.9f), Ui.Font.Display, TextAnchor.MiddleCenter, 2f);
                Ui.Text(r, p.Text, size, p.Color, Ui.Font.Display, TextAnchor.MiddleCenter, 2f);
                Ui.Alpha = 1f;
            }
        }

        // --------------------------------------------------------------- HUD do jogador (topo do ecrã)
        private static void DrawPlayerHUD(GameManager gm, float k)
        {
            Ui.Alpha = k;
            Ui.Offset = new Vector2(0f, (1f - k) * -20f);
            float x = 36f, y = 28f;

            // Esquerda: operação + vida + diamantes
            var left = new Rect(x, y, 360f, 112f);
            Ui.Tex(new Rect(0, 0, 640f, 190f), Ui.HGradient, new Color(0, 0, 0, 0.55f));
            Ui.Text(new Rect(x, y, 360f, 18f), $"OP {gm.LevelIndex + 1:00}  //  {gm.Level.Name.ToUpperInvariant()}", 14f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            Ui.Text(new Rect(x, y + 26f, 100f, 18f), "VIDA", 12f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            float hp = gm.Player != null ? gm.Player.Health.Normalized : 0f;
            Widgets.Segments(new Rect(x + 60f, y + 30f, 220f, 10f), hp, 4, hp > 0.3f ? Ui.TextMain : Ui.Accent, Ui.A(Ui.Line, 0.9f), 4f);
            Ui.IconAt(new Rect(x, y + 56f, 18f, 18f), Ui.Icon.Diamond, Ui.Gem);
            Ui.Text(new Rect(x + 28f, y + 52f, 200f, 26f), $"{gm.GemsCollected} / {gm.TotalGems}", 20f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 1.5f);
            Ui.IconAt(new Rect(x + 120f, y + 56f, 18f, 18f), Ui.Icon.Clock, Ui.TextDim);
            Ui.Text(new Rect(x + 148f, y + 52f, 200f, 26f), MenuUI.FormatTime(gm.PlayTime), 20f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleLeft, 1.5f);

            // Centro: alvos + alerta da zona
            float cx = Ui.W / 2f;
            Ui.Tex(new Rect(cx - 360f, -60f, 720f, 220f), Ui.Glow, new Color(0, 0, 0, 0.75f));
            Ui.Text(new Rect(cx - 200f, y - 2f, 400f, 18f), "ALVOS", 12f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleCenter, 3f);
            Ui.Text(new Rect(cx - 200f, y + 14f, 400f, 44f), $"{gm.EnemiesKilled} / {gm.TotalEnemies}", 40f, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleCenter, 3f);
            int n = Mathf.Max(1, gm.TotalEnemies);
            float pw = 18f, pg = 6f, px = cx - (n * pw + (n - 1) * pg) / 2f;
            for (int i = 0; i < n; i++)
                Ui.Fill(new Rect(px + i * (pw + pg), y + 62f, pw, 3f), i < gm.EnemiesKilled ? Ui.Accent : Ui.LineHi);

            int zone = GuardSquad.ZoneAlert;
            string zoneText = zone == 0 ? "ZONA CALMA" : zone == 1 ? "ZONA EM ALERTA" : zone == 2 ? "ALERTA ELEVADO" : "ALERTA MÁXIMO";
            if (gm.Detections > 0) zoneText += $"  ·  DETETADO {gm.Detections}×";
            Color zc = zone == 0 ? Ui.TextDim : zone == 1 ? Ui.Warn : Ui.Accent;
            float zw = Ui.TextWidth(zoneText, 13f, Ui.Font.Mono, 2f) + 44f;
            var zr = new Rect(cx - zw / 2f, y + 78f, zw, 26f);
            Ui.Fill(zr, new Color(0, 0, 0, 0.55f));
            Ui.Frame(zr, Ui.A(zc, 0.7f));
            bool blink = zone == 0 || Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.55f;
            if (blink) Ui.Fill(new Rect(zr.x + 12f, zr.center.y - 4f, 8f, 8f), zc);
            Ui.Text(new Rect(zr.x + 28f, zr.y, zr.width - 32f, zr.height), zoneText, 13f, zc, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);

            // Canto inferior direito: lembrete da pausa
            Widgets.KeyCap(new Rect(Ui.W - 140f, Ui.H - 56f, 46f, 26f), "ESC", 13f);
            Ui.Text(new Rect(Ui.W - 86f, Ui.H - 56f, 80f, 26f), "PAUSA", 13f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);

            Ui.Alpha = 1f;
            Ui.Offset = Vector2.zero;
        }

        // --------------------------------------------------------------- Painel de debug das FSMs
        private void DrawDebugPanel()
        {
            const float width = 380f;
            float x = Ui.W - width - 24f;
            float y = 150f;

            float height = 44f;
            foreach (var o in _owners) height += 30f + Mathf.Min(3, o.StateMachine.History.Count) * 17f + 8f;
            height = Mathf.Min(height, Ui.H - y - 90f);
            var panel = new Rect(x, y, width, height);
            Ui.Fill(panel, Ui.A(Ui.Black, 0.72f));
            Ui.Frame(panel, Ui.A(Ui.Line, 0.9f));
            Ui.Text(new Rect(x + 14f, y + 10f, width, 18f), "// MÁQUINAS DE ESTADOS", 13f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 1.5f);
            Ui.Text(new Rect(x, y + 10f, width - 14f, 18f), "F1", 12f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleRight);
            y += 40f;

            foreach (var owner in _owners)
            {
                if (y > panel.yMax - 30f) break;
                var sm = owner.StateMachine;
                var st = sm.CurrentState;
                Ui.Fill(new Rect(x + 14f, y + 7f, 6f, 6f), st != null ? st.DebugColor : Color.white);
                Ui.Text(new Rect(x + 28f, y, 150f, 20f), owner.DisplayName, 15f, Ui.TextMain, Ui.Font.Body);
                Ui.Text(new Rect(x + 150f, y, 170f, 20f), st?.Name, 15f, st != null ? st.DebugColor : Color.white, Ui.Font.Display, TextAnchor.MiddleLeft, 0.5f);
                Ui.Text(new Rect(x, y, width - 14f, 20f), $"{sm.TimeInState:0.0}s", 12f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleRight);
                y += 24f;

                int lines = Mathf.Min(3, sm.History.Count);
                for (int i = 0; i < lines; i++)
                {
                    Ui.Text(new Rect(x + 28f, y, width - 40f, 16f), sm.History[i], 11.5f, i == 0 ? Ui.TextDim : Ui.TextFaint, Ui.Font.Mono);
                    y += 17f;
                }
                y += 14f;
            }
        }
    }
}
