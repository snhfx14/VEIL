using System.Collections.Generic;
using AulaFSM.Enemy;
using AulaFSM.Player;
using AulaFSM.UI;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Interface da missão durante o jogo (mesma identidade visual dos menus):
    ///  - lista compacta de objetivos (próximo destacado, concluídos riscados, novos a entrar);
    ///  - aviso animado quando um objetivo é concluído ou revelado;
    ///  - marcadores discretos nos objetos/guardas relevantes (com seta na margem se estiverem fora do ecrã);
    ///  - indicação de interação ao passar o rato / ao chegar a um objeto, e barra de progresso;
    ///  - painel do minijogo de hacking (canto inferior: o jogo continua visível — o jogador está vulnerável).
    /// Nada aqui é clicável (exceto o painel de hacking, que pertence ao minijogo).
    /// </summary>
    public class MissionHUD : MonoBehaviour
    {
        // Painel do minijogo em píxeis de ecrã (coordenadas IMGUI) — usado pelo input do jogador
        private static Rect _hackPanel;
        private static int _hackFrame = -10;

        public static bool HackPanelContains(Vector2 guiPoint) => Time.frameCount - _hackFrame <= 2 && _hackPanel.Contains(guiPoint);

        private struct Toast { public string Kicker, Title; public bool Important; public float Born; public Color Color; }
        private readonly List<Toast> _toasts = new List<Toast>();
        private MissionManager _mission;
        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private Interactable _hover;
        private string _hexLine = "";
        private float _hexTimer;

        private void Start() => Bind();

        private void Bind()
        {
            if (_mission != null || MissionManager.Instance == null) return;
            _mission = MissionManager.Instance;
            _mission.ObjectiveCompleted += o => _toasts.Add(new Toast
            {
                Kicker = o.Optional ? "OBJETIVO OPCIONAL CONCLUÍDO" : "OBJETIVO CONCLUÍDO",
                Title = o.Title, Important = o.Def.important, Born = Time.unscaledTime, Color = Ui.Accent
            });
            _mission.ObjectiveRevealed += o => _toasts.Add(new Toast
            {
                Kicker = "NOVO OBJETIVO", Title = o.Title, Born = Time.unscaledTime + 0.4f, Color = Ui.Gem
            });
        }

        private void Update()
        {
            Bind();
            // objeto interativo debaixo do rato (para mostrar o que acontece se clicar)
            _hover = null;
            var cam = Camera.main;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var gm = GameManager.Instance;
            if (cam == null || mouse == null || gm == null || !gm.IsPlaying) return;
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            int n = Physics.RaycastNonAlloc(ray, _hits, 200f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var it = _hits[i].collider.GetComponentInParent<Interactable>();
                if (it != null && it.Clickable && _hits[i].distance < best) { best = _hits[i].distance; _hover = it; }
            }
            if (_hover == null && new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter))
                _hover = Interactable.Nearest(ray.GetPoint(enter), 1.3f);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var gm = GameManager.Instance;
            if (gm == null || _mission == null || !(gm.StateMachine.CurrentState is GamePlayingState)) return;
            GUI.depth = -2;
            Ui.BeginFrame();

            var player = gm.Player;
            DrawRoomName(player);
            DrawMarkers(player);
            DrawGuardMarkers();
            DrawInteraction(player);
            DrawObjectives();
            DrawToasts();
            Ui.Alpha = 1f;
            Ui.Offset = Vector2.zero;
        }

        // ================================================================== Sala atual
        private string _room = "";
        private float _roomSince = -99f;

        /// <summary>Nome da sala onde o jogador está (por baixo do alerta da zona); destaca-se ao entrar numa nova.</summary>
        private void DrawRoomName(PlayerController player)
        {
            if (player == null) return;
            var room = LevelLayout.RoomAt(player.transform.position);
            string name = string.IsNullOrEmpty(room.Name) ? "" : room.Name;
            if (name != _room) { _room = name; _roomSince = Time.unscaledTime; }
            if (name.Length == 0) return;
            float k = Mathf.Clamp01(1f - (Time.unscaledTime - _roomSince) / 2.5f);
            float cx = Ui.W / 2f, y = 142f;
            Color c = Color.Lerp(Ui.TextDim, Ui.TextMain, k);
            Ui.Text(new Rect(cx - 300f + 1f, y + 1f, 600f, 20f), name, 14f + 4f * k, new Color(0, 0, 0, 0.8f), Ui.Font.Mono, TextAnchor.MiddleCenter, 3f);
            Ui.Text(new Rect(cx - 300f, y, 600f, 20f), name, 14f + 4f * k, c, Ui.Font.Mono, TextAnchor.MiddleCenter, 3f);
            if (k > 0f) Ui.Fill(new Rect(cx - 60f * k, y + 24f, 120f * k, 2f), Ui.A(Ui.Accent, k));
        }

        // ================================================================== Lista de objetivos
        private void DrawObjectives()
        {
            float x = 36f, y = 168f, w = 380f;
            var next = _mission.Next;
            Ui.Tex(new Rect(0f, y - 20f, w + 160f, 40f + _mission.Objectives.Count * 32f), Ui.HGradient, new Color(0, 0, 0, 0.5f));
            Ui.Text(new Rect(x, y, 200f, 18f), "// OBJETIVOS", 13f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            Ui.Text(new Rect(x, y, w, 18f), _mission.Def.codename, 13f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleRight, 2f);
            y += 28f;

            foreach (var o in _mission.Objectives)
            {
                if (!o.Revealed) continue;
                float since = Time.unscaledTime - o.RevealedAt;
                float enter = o.RevealedAt < 0f ? 1f : Ui.EaseOut(since / 0.45f);
                if (enter <= 0f) continue;
                Ui.Alpha = enter;
                Ui.Offset = new Vector2((1f - enter) * -30f, 0f);

                bool isNext = o == next;
                float doneFlash = o.Done ? Mathf.Clamp01(1f - (Time.unscaledTime - o.CompletedAt) / 1.2f) : 0f;
                var row = new Rect(x - 12f, y - 3f, w + 12f, 28f);
                if (isNext) Ui.Fill(new Rect(row.x, row.y, 3f, row.height), Ui.Accent);
                if (doneFlash > 0f) Ui.Fill(row, Ui.A(Ui.Accent, 0.25f * doneFlash));

                // caixa de verificação
                var box = new Rect(x, y + 4f, 14f, 14f);
                if (o.Done)
                {
                    Ui.Fill(box, Ui.A(Ui.Accent, o.Optional ? 0.6f : 1f));
                    Ui.IconAt(new Rect(box.x + 1f, box.y + 1f, 12f, 12f), Ui.Icon.Check, Ui.Black);
                }
                else Ui.Frame(box, isNext ? Ui.TextMain : Ui.TextFaint, 1.5f);

                Color tc = o.Done ? Ui.TextFaint : isNext ? Ui.TextMain : o.Optional ? Ui.TextDim : Ui.TextMain;
                string title = o.Title;
                float tw = Ui.TextWidth(title, 17f, Ui.Font.Body);
                Ui.Text(new Rect(x + 26f, y, w - 90f, 22f), title, 17f, tc, Ui.Font.Body);
                if (o.Done) Ui.HLine(x + 26f, y + 11.5f, Mathf.Min(tw, w - 90f), Ui.A(Ui.TextFaint, 0.9f));

                string right = o.ShowCount && !o.Done ? $"{o.Progress}/{o.Target}" : o.Optional ? "OPCIONAL" : "";
                if (since < 3f && o.RevealedAt > 0f && !o.Done) right = "NOVO";
                // a etiqueta só aparece se não tapar o título
                if (right.Length > 0 && 26f + tw + 12f + Ui.TextWidth(right, 12f, Ui.Font.Mono, 1.5f) > w) right = o.ShowCount && !o.Done ? right : "";
                if (right.Length > 0)
                    Ui.Text(new Rect(x, y, w, 22f), right, 12f, right == "NOVO" ? Ui.Gem : o.Optional && !o.ShowCount ? Ui.TextFaint : Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleRight, 1.5f);
                y += 30f;
            }
            Ui.Alpha = 1f;
            Ui.Offset = Vector2.zero;

            if (_mission.ExtractionReady)
            {
                bool blink = Mathf.Repeat(Time.unscaledTime, 1f) < 0.7f;
                Ui.Text(new Rect(x, y + 4f, w, 18f), blink ? "► DIRIGE-TE À SAÍDA" : "", 13f, Ui.Ok, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            }
        }

        // ================================================================== Avisos animados
        private void DrawToasts()
        {
            for (int i = _toasts.Count - 1; i >= 0; i--)
                if (Time.unscaledTime - _toasts[i].Born > 3.2f) _toasts.RemoveAt(i);
            if (_toasts.Count == 0) return;

            // mostra um de cada vez (o mais antigo primeiro)
            var t = _toasts[0];
            float age = Time.unscaledTime - t.Born;
            if (age < 0f) return;
            float inK = Ui.EaseOut(age / 0.35f), outK = 1f - Ui.EaseInOut((age - 2.6f) / 0.5f);
            float a = Mathf.Min(inK, outK);
            if (a <= 0f) { _toasts.RemoveAt(0); return; }

            float cx = Ui.W / 2f, y = Ui.H * 0.2f;
            float size = t.Important ? 34f : 26f;
            float tw = Mathf.Max(Ui.TextWidth(t.Title, size, Ui.Font.Display, 3f), 300f) + 80f;
            Ui.Alpha = a;
            Ui.Tex(new Rect(cx - tw * 0.8f, y - 50f, tw * 1.6f, 150f), Ui.Glow, new Color(0, 0, 0, 0.7f));
            float line = Ui.EaseOut(age / 0.6f) * tw;
            Ui.Fill(new Rect(cx - line / 2f, y + size + 30f, line, 2f), t.Color);
            Ui.Text(new Rect(cx - 400f, y - 6f, 800f, 20f), t.Kicker, 13f, t.Color, Ui.Font.Mono, TextAnchor.MiddleCenter, 3f);
            Ui.Offset = new Vector2(0f, (1f - inK) * 10f);
            Ui.Text(new Rect(cx - 600f, y + 16f, 1200f, size + 8f), t.Title.ToUpperInvariant(), size, Ui.TextMain, Ui.Font.Display, TextAnchor.MiddleCenter, 3f);
            Ui.Offset = Vector2.zero;
            if (t.Important && age < 0.5f) Ui.Fill(new Rect(0, 0, Ui.W, Ui.H), Ui.A(t.Color, 0.06f * (1f - age / 0.5f)));
            Ui.Alpha = 1f;
        }

        // ================================================================== Marcadores no mundo
        private static bool ToScreen(Vector3 world, out Vector2 p, out bool onScreen)
        {
            p = Vector2.zero;
            onScreen = false;
            var cam = Camera.main;
            if (cam == null) return false;
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z < 0f) { sp.x = Screen.width - sp.x; sp.y = Screen.height - sp.y; }
            p = new Vector2(sp.x / Ui.S, (Screen.height - sp.y) / Ui.S);
            onScreen = sp.z > 0f && p.x > 40f && p.x < Ui.W - 40f && p.y > 40f && p.y < Ui.H - 40f;
            return true;
        }

        private static Ui.Icon IconFor(Interactable it)
        {
            switch (it.ObjectiveKind)
            {
                case ObjectiveType.Hack: return Ui.Icon.Terminal;
                case ObjectiveType.DisableCameras: return Ui.Icon.Eye;
                case ObjectiveType.OpenDoor: return Ui.Icon.Lock;
                case ObjectiveType.StealKeycard: return Ui.Icon.Card;
                case ObjectiveType.Sabotage: return Ui.Icon.Bolt;
                case ObjectiveType.CollectIntel: return Ui.Icon.Doc;
                case ObjectiveType.Extract: return Ui.Icon.Exit;
                default: return Ui.Icon.Target;
            }
        }

        private void DrawMarkers(PlayerController player)
        {
            var next = _mission.Next;
            foreach (var it in Interactable.All)
            {
                if (it == null || !it.IsObjectiveTarget || it.Completed) continue;
                bool locked = !it.MarkerAvailable || (it is SecurityDoor d && !d.PlayerCanOpen);
                bool primary = next != null && next.Def.type == it.ObjectiveKind && (string.IsNullOrEmpty(next.Def.tag) || next.Def.tag == it.Tag);
                if (!ToScreen(it.MarkerPoint, out var p, out bool onScreen)) continue;
                float dist = player != null ? it.FlatDistance(player.transform.position) : 0f;
                string label = it is SecurityDoor door ? $"{it.Label} · {door.Requirement}" : it.Label;
                Color c = locked ? Ui.TextFaint : primary ? Ui.Accent : Ui.TextMain;
                if (onScreen) Marker(p, IconFor(it), label, dist, c, primary);
                else if (primary) EdgeArrow(p, IconFor(it), c);
            }
        }

        private void DrawGuardMarkers()
        {
            foreach (var e in EnemyAI.All)
            {
                if (e == null || e.Health.IsDead) continue;
                bool target = !string.IsNullOrEmpty(e.TargetTag) && IsTargetActive(e.TargetTag);
                bool carrier = e.IsMarked && !string.IsNullOrEmpty(e.KeycardId) && !_mission.HasKeycard(e.KeycardId);
                if (!target && !carrier) continue;
                if (!ToScreen(e.transform.position + Vector3.up * 3.1f, out var p, out bool onScreen) || !onScreen) continue;
                string label = target ? (string.IsNullOrEmpty(e.RoleLabel) ? "ALVO" : e.RoleLabel) : $"CARTÃO {e.KeycardId}";
                Marker(p, target ? Ui.Icon.Target : Ui.Icon.Card, label, -1f, target ? Ui.Accent : Ui.Warn, false);
            }
        }

        private bool IsTargetActive(string tag)
        {
            foreach (var o in _mission.Objectives)
                if (o.Def.type == ObjectiveType.EliminateTarget && o.Def.tag == tag && o.Revealed && !o.Done) return true;
            return false;
        }

        private static void Marker(Vector2 p, Ui.Icon icon, string label, float dist, Color c, bool primary)
        {
            float bob = Mathf.Sin(Time.unscaledTime * 3f) * 3f;
            float s = primary ? 26f : 20f;
            var box = new Rect(p.x - s / 2f, p.y - s / 2f + bob, s, s);
            Ui.Fill(box, new Color(0, 0, 0, 0.55f));
            Ui.Brackets(new Rect(box.x - 3f, box.y - 3f, box.width + 6f, box.height + 6f), c, 6f, 1.5f);
            Ui.IconAt(new Rect(box.x + 4f, box.y + 4f, s - 8f, s - 8f), icon, c);
            string text = dist >= 0f ? $"{label}  {dist:0}M" : label;
            Ui.Text(new Rect(p.x - 150f + 1f, box.yMax + 5f + 1f, 300f, 16f), text, 12f, new Color(0, 0, 0, 0.85f), Ui.Font.Mono, TextAnchor.MiddleCenter, 1.5f);
            Ui.Text(new Rect(p.x - 150f, box.yMax + 5f, 300f, 16f), text, 12f, Ui.A(c, primary ? 1f : 0.85f), Ui.Font.Mono, TextAnchor.MiddleCenter, 1.5f);
        }

        /// <summary>Seta na margem do ecrã a apontar para o próximo objetivo fora de vista.</summary>
        private static void EdgeArrow(Vector2 p, Ui.Icon icon, Color c)
        {
            Vector2 center = new Vector2(Ui.W / 2f, Ui.H / 2f);
            Vector2 dir = (p - center).normalized;
            float m = 60f;
            float tx = dir.x != 0f ? ((dir.x > 0 ? Ui.W - m : m) - center.x) / dir.x : float.MaxValue;
            float ty = dir.y != 0f ? ((dir.y > 0 ? Ui.H - m : m) - center.y) / dir.y : float.MaxValue;
            Vector2 e = center + dir * Mathf.Min(Mathf.Abs(tx), Mathf.Abs(ty));
            var box = new Rect(e.x - 14f, e.y - 14f, 28f, 28f);
            Ui.Fill(box, new Color(0, 0, 0, 0.6f));
            Ui.Frame(box, Ui.A(c, 0.9f), 1.5f);
            Ui.IconAt(new Rect(box.x + 6f, box.y + 6f, 16f, 16f), icon, c);
            Vector2 tip = e + dir * 24f;
            Ui.Fill(new Rect(tip.x - 3f, tip.y - 3f, 6f, 6f), c);
        }

        // ================================================================== Interação (indicação, progresso, hacking)
        private void DrawInteraction(PlayerController player)
        {
            if (player == null) return;

            // Hacking: painel do minijogo
            if (player.IsInteracting && player.InteractState.Target is HackTerminal term)
            {
                DrawHackPanel(term);
                return;
            }

            // Outras interações: barra de progresso por cima do objeto
            if (player.IsInteracting && player.InteractState.Target != null)
            {
                var it = player.InteractState.Target;
                if (ToScreen(it.MarkerPoint, out var p, out _))
                {
                    var bar = new Rect(p.x - 80f, p.y + 26f, 160f, 4f);
                    Ui.Text(new Rect(p.x - 150f, p.y, 300f, 20f), $"{it.Verb}  {Mathf.RoundToInt(it.Progress * 100f)}%", 14f, Ui.TextMain, Ui.Font.Mono, TextAnchor.MiddleCenter, 2f);
                    Ui.Fill(bar, new Color(0, 0, 0, 0.7f));
                    Ui.Fill(new Rect(bar.x, bar.y, bar.width * it.Progress, bar.height), Ui.Accent);
                }
                return;
            }

            // Indicação do que o clique faz (rato por cima ou a caminho de um objeto)
            var show = _hover != null ? _hover : player.InteractTarget;
            if (show == null || show.Completed) return;
            if (!ToScreen(show.transform.position + Vector3.up * 0.2f, out var q, out bool on) || !on) return;
            string verb = show.NeedsInteraction ? show.Verb : "IR";
            string text = show is SecurityDoor door && !door.PlayerCanOpen ? door.Requirement : $"{verb} · {show.Label}";
            float tw = Ui.TextWidth(text, 13f, Ui.Font.Mono, 1.5f) + 26f;
            var r = new Rect(q.x - tw / 2f, q.y + 18f, tw, 24f);
            Ui.Fill(r, new Color(0, 0, 0, 0.7f));
            Ui.Frame(r, Ui.A(Ui.TextDim, 0.6f));
            Ui.Text(r, text, 13f, Ui.TextMain, Ui.Font.Mono, TextAnchor.MiddleCenter, 1.5f);
        }

        private void DrawHackPanel(HackTerminal t)
        {
            float w = Mathf.Min(680f, Ui.W - 80f), h = 196f;
            var r = new Rect((Ui.W - w) / 2f, Ui.H - h - 70f, w, h);
            _hackPanel = Ui.R(r);
            _hackFrame = Time.frameCount;

            float miss = Mathf.Clamp01(1f - (Time.unscaledTime - t.LastMissTime) / 0.5f);
            float hit = Mathf.Clamp01(1f - (Time.unscaledTime - t.LastHitTime) / 0.4f);
            Ui.Fill(r, new Color(0.03f, 0.04f, 0.05f, 0.88f));
            Ui.Frame(r, Color.Lerp(Ui.Line, Ui.Accent, miss));
            Ui.Brackets(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), Color.Lerp(Ui.LineHi, Ui.Accent, miss), 14f, 2f);

            // cabeçalho + linha de "código" decorativa
            Ui.Text(new Rect(r.x + 22f, r.y + 14f, w, 18f), $"// INTRUSÃO  ·  {t.Label}", 13f, Ui.Accent, Ui.Font.Mono, TextAnchor.MiddleLeft, 2f);
            _hexTimer -= Time.unscaledDeltaTime;
            if (_hexTimer <= 0f)
            {
                _hexTimer = 0.08f;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(Random.Range(0, 65536).ToString("X4")).Append(' ');
                _hexLine = sb.ToString();
            }
            Ui.Text(new Rect(r.x, r.y + 14f, w - 22f, 18f), _hexLine, 11f, Ui.A(Ui.TextFaint, 0.8f), Ui.Font.Mono, TextAnchor.MiddleRight);

            // nós
            for (int i = 0; i < HackTerminal.Nodes; i++)
            {
                var nb = new Rect(r.x + 22f + i * 98f, r.y + 44f, 86f, 26f);
                bool locked = i < t.Locked;
                bool flash = locked && i == t.Locked - 1 && hit > 0f;
                if (locked) Ui.Fill(nb, Ui.A(Ui.Accent, flash ? 0.6f + 0.4f * hit : 0.85f));
                Ui.Frame(nb, locked ? Ui.Accent : i == t.Locked ? Ui.TextMain : Ui.Line);
                Ui.Text(nb, locked ? "TRANCADO" : $"NÓ 0{i + 1}", 12f, locked ? Ui.Black : i == t.Locked ? Ui.TextMain : Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleCenter, 1.5f);
            }
            Ui.Text(new Rect(r.x, r.y + 44f, w - 22f, 26f), miss > 0f ? "ERRO — RUÍDO DETETÁVEL" : $"SINAL {t.Locked}/{HackTerminal.Nodes}", 13f,
                miss > 0f ? Ui.Accent : Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleRight, 2f);

            // barra com janela de sinal e cursor
            var track = new Rect(r.x + 22f, r.y + 92f, w - 44f, 34f);
            Ui.Fill(track, new Color(1f, 1f, 1f, 0.04f));
            for (int i = 0; i <= 20; i++) Ui.VLine(track.x + track.width * i / 20f, track.yMax - (i % 5 == 0 ? 10f : 5f), i % 5 == 0 ? 10f : 5f, Ui.A(Ui.LineHi, 0.8f));
            var win = new Rect(track.x + track.width * (t.WindowCenter - t.WindowWidth / 2f), track.y, track.width * t.WindowWidth, track.height);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);
            Ui.Fill(win, Ui.A(Ui.Accent, 0.22f + 0.12f * pulse));
            Ui.Frame(win, Ui.Accent, 1.5f);
            float cxp = track.x + track.width * t.Cursor;
            Ui.Tex(new Rect(cxp - 18f, track.y - 10f, 36f, track.height + 20f), Ui.Glow, Ui.A(Ui.TextMain, 0.35f));
            Ui.Fill(new Rect(cxp - 1.5f, track.y - 6f, 3f, track.height + 12f), Ui.TextMain);
            Ui.Frame(track, Ui.Line);

            // instruções
            Widgets.KeyCap(new Rect(r.x + 22f, r.yMax - 46f, 84f, 28f), "ESPAÇO", 13f);
            Ui.Text(new Rect(r.x + 118f, r.yMax - 46f, w, 28f), "ou CLIQUE aqui quando o cursor estiver no sinal", 15f, Ui.TextDim, Ui.Font.Body);
            Ui.Text(new Rect(r.x, r.yMax - 46f, w - 22f, 28f), "clica no chão para abandonar", 12f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleRight, 1f);
        }
    }
}
