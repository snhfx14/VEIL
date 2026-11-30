using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AulaFSM.UI
{
    /// <summary>
    /// Navegação por teclado partilhada pelos ecrãs: ↑/↓ (ou W/S) mudam o foco, Enter/Espaço ativa,
    /// ←/→ ajustam o controlo focado, Esc volta atrás. O rato e o teclado convivem: passar o rato
    /// por cima de um controlo dá-lhe o foco.
    /// </summary>
    public static class Nav
    {
        public static int Focus = -1;
        public static int X { get; private set; }            // ←/→ neste frame (-1, 0, 1)
        public static bool Back { get; private set; }         // Esc neste frame (ainda não consumido)
        public static bool TabNext { get; private set; }      // Tab / E
        public static bool TabPrev { get; private set; }      // Shift+Tab / Q
        public static bool MouseMoved { get; private set; }
        public static int BackConsumedFrame = -1;

        private static int _count, _prevCount, _move;
        private static bool _activate;
        private static Vector2 _lastMouse;
        private static int _lastFocus = -1;

        public static void BeginFrame()
        {
            _prevCount = _count;
            _count = 0;
            var kb = Keyboard.current;
            _move = 0; X = 0; _activate = false; Back = false; TabNext = TabPrev = false;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) _move = -1;
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) _move = 1;
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) X = -1;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) X = 1;
                _activate = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
                Back = kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame;
                bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                TabNext = (kb.tabKey.wasPressedThisFrame && !shift) || kb.eKey.wasPressedThisFrame;
                TabPrev = (kb.tabKey.wasPressedThisFrame && shift) || kb.qKey.wasPressedThisFrame;
            }
            MouseMoved = (Ui.Mouse - _lastMouse).sqrMagnitude > 0.5f;
            _lastMouse = Ui.Mouse;

            if (_move != 0 && _prevCount > 0)
                Focus = Focus < 0 ? (_move > 0 ? 0 : _prevCount - 1) : (Focus + _move + _prevCount) % _prevCount;
            if (Focus >= _prevCount && _prevCount > 0) Focus = _prevCount - 1;
            if (Focus != _lastFocus && Focus >= 0) Ui.SoundHover();
            _lastFocus = Focus;
        }

        /// <summary>Esquece o foco (ao mudar de ecrã).</summary>
        public static void Reset(int focus = -1)
        {
            Focus = focus;
            _lastFocus = focus;
        }

        public static int Register() => _count++;

        public static void HoverFocus(int index, bool hovering)
        {
            if (hovering && MouseMoved && Focus != index)
            {
                Focus = index;
                _lastFocus = index;
                Ui.SoundHover();
            }
        }

        /// <summary>Enter sem nenhum controlo focado (ex.: iniciar o nível selecionado).</summary>
        public static bool ConsumeUnfocusedActivate()
        {
            if (!_activate || Focus >= 0) return false;
            _activate = false;
            return true;
        }

        public static bool ConsumeActivate(int index)
        {
            if (!_activate || Focus != index) return false;
            _activate = false;
            return true;
        }

        /// <summary>Esc/Backspace: devolve true uma vez e marca o frame (o GameManager não volta a usar a tecla).</summary>
        public static bool ConsumeBack()
        {
            if (!Back) return false;
            Back = false;
            BackConsumedFrame = Time.frameCount;
            return true;
        }
    }

    /// <summary>Controlos interativos com a identidade do jogo (botões, separadores, sliders, seletores).</summary>
    public static class Widgets
    {
        public enum Kind { Normal, Primary, Ghost }

        private static string _pressedId;
        private static int _pressedFrame;
        private static string _dragId;
        private static readonly Dictionary<string, float> Flash = new Dictionary<string, float>();

        /// <summary>Retângulos (em píxeis de ecrã) dos controlos desenhados no último frame — usado pela validação automática.</summary>
        public static readonly Dictionary<string, Rect> LastRects = new Dictionary<string, Rect>();
        private static int _rectsFrame = -1;

        /// <summary>Regista um controlo desenhado à mão (ex.: cartões de nível) para a validação automática.</summary>
        public static void Mark(string id, Rect r) => Track(id, r);

        private static void Track(string id, Rect r)
        {
            if (_rectsFrame != Time.frameCount) { LastRects.Clear(); _rectsFrame = Time.frameCount; }
            LastRects[id] = Ui.R(r);
        }

        /// <summary>Clique = carregar E largar dentro do mesmo controlo (largar fora cancela).</summary>
        private static bool Clicked(string id, bool hover)
        {
            if (Ui.MousePressed && hover) { _pressedId = id; _pressedFrame = Time.frameCount; }
            if (Ui.MouseReleased && _pressedId == id)
            {
                _pressedId = null;
                return hover;
            }
            if (!Ui.MouseDown && !Ui.MouseReleased && _pressedId == id && Time.frameCount > _pressedFrame + 1) _pressedId = null;
            return false;
        }

        private static bool IsPressed(string id, bool hover) => hover && Ui.MouseDown && _pressedId == id;

        // ------------------------------------------------------------------ Botão principal dos menus
        public static bool Button(string id, Rect r, string label, string sub = null, Kind kind = Kind.Normal,
            bool enabled = true, string tag = null, float labelSize = 26f)
        {
            Track(id, r);
            int nav = enabled ? Nav.Register() : -1;
            bool hover = enabled && Ui.Contains(r, Ui.Mouse);
            if (enabled) Nav.HoverFocus(nav, hover);
            bool focused = enabled && Nav.Focus == nav;
            float h = Ui.Smooth(id + "#h", focused || hover ? 1f : 0f, 16f);
            bool pressed = IsPressed(id, hover);
            bool activated = enabled && (Clicked(id, hover) || Nav.ConsumeActivate(nav));
            if (activated) { Flash[id] = Ui.T; Ui.SoundConfirm(); }
            Flash.TryGetValue(id, out float ft);
            float flash = Mathf.Clamp01(1f - (Ui.T - ft) / 0.25f);

            Color labelColor = !enabled ? Ui.TextFaint : Ui.TextMain;
            switch (kind)
            {
                case Kind.Primary:
                    Ui.Fill(r, Ui.Mul(Color.Lerp(Ui.Mul(Ui.Accent, 0.82f), Ui.Accent, h), pressed ? 0.85f : 1f));
                    Ui.Fill(new Rect(r.x, r.yMax - 3, r.width, 3), new Color(0, 0, 0, 0.25f));
                    labelColor = enabled ? Ui.Black : Ui.TextFaint;
                    if (!enabled) Ui.Fill(r, Ui.PanelHi);
                    break;
                case Kind.Ghost:
                    Ui.Fill(r, Ui.A(Ui.PanelHi, 0.6f * h));
                    break;
                default:
                    Ui.Fill(r, Ui.A(Color.Lerp(Ui.Panel, Ui.PanelHi, h), 0.72f + 0.2f * h));
                    Ui.Frame(r, Color.Lerp(Ui.Line, Ui.LineHi, h));
                    // barra de destaque à esquerda (cresce com o hover)
                    Ui.Fill(new Rect(r.x, r.y, 2f + 4f * h, r.height), Ui.A(Ui.Accent, enabled ? Mathf.Max(0.0f, h) : 0f));
                    break;
            }
            if (flash > 0f) Ui.Fill(r, new Color(1, 1, 1, 0.18f * flash));

            float pad = kind == Kind.Ghost ? 12f : 26f;
            float shift = kind == Kind.Primary ? 0f : 8f * h;
            float x = r.x + pad + shift;
            // Ecrãs estreitos: o rótulo encolhe para caber (nunca passa por baixo da seta)
            float room = r.width - pad - (string.IsNullOrEmpty(tag) ? 0f : 44f) - (kind == Kind.Ghost ? 12f : 52f);
            float lw = Ui.TextWidth(label, labelSize, Ui.Font.Display, 2.5f);
            if (lw > room && room > 0f) labelSize = Mathf.Max(14f, labelSize * room / lw);
            if (!string.IsNullOrEmpty(tag))
            {
                Ui.Text(new Rect(x, r.y, 40, r.height), tag, 15f, kind == Kind.Primary ? Ui.A(Ui.Black, 0.6f) : Color.Lerp(Ui.TextFaint, Ui.Accent, h), Ui.Font.Mono);
                x += 44f;
            }
            if (string.IsNullOrEmpty(sub))
                Ui.Text(new Rect(x, r.y, r.width, r.height), label, labelSize, labelColor, Ui.Font.Display, TextAnchor.MiddleLeft, 2.5f);
            else
            {
                Ui.Text(new Rect(x, r.y + r.height * 0.5f - labelSize * 0.95f, r.width, labelSize * 1.2f), label, labelSize, labelColor, Ui.Font.Display, TextAnchor.MiddleLeft, 2.5f);
                Ui.Text(new Rect(x, r.y + r.height * 0.5f + 2f, r.width, 22f), sub, 15f,
                    kind == Kind.Primary ? Ui.A(Ui.Black, 0.65f) : (enabled ? Ui.TextDim : Ui.TextFaint), Ui.Font.Mono, TextAnchor.MiddleLeft, 0.5f);
            }
            // seta à direita (aparece com o hover)
            if (kind != Kind.Ghost && enabled)
            {
                float a = kind == Kind.Primary ? 0.55f + 0.45f * h : h;
                Color ac = kind == Kind.Primary ? Ui.Black : Ui.Accent;
                Ui.IconAt(new Rect(r.xMax - 40f + 6f * h, r.center.y - 9f, 18f, 18f), Ui.Icon.ArrowRight, Ui.A(ac, a));
            }
            return activated;
        }

        /// <summary>"‹ VOLTAR  [ESC]" — também responde à tecla Esc.</summary>
        public static bool BackButton(string id, Rect r, string label = "VOLTAR")
        {
            Track(id, r);
            bool hover = Ui.Contains(r, Ui.Mouse);
            float h = Ui.Smooth(id + "#h", hover ? 1f : 0f, 16f);
            bool activated = Clicked(id, hover) || Nav.ConsumeBack();
            Ui.IconAt(new Rect(r.x - 6f * h, r.center.y - 10f, 20f, 20f), Ui.Icon.ArrowLeft, Color.Lerp(Ui.TextDim, Ui.Accent, h));
            Ui.Text(new Rect(r.x + 30f, r.y, 200f, r.height), label, 20f, Color.Lerp(Ui.TextDim, Ui.TextMain, h), Ui.Font.Display, TextAnchor.MiddleLeft, 2.5f);
            float lw = Ui.TextWidth(label, 20f, Ui.Font.Display, 2.5f);
            KeyCap(new Rect(r.x + 30f + lw + 16f, r.center.y - 13f, 46f, 26f), "ESC", 13f);
            if (activated) Ui.SoundBack();
            return activated;
        }

        // ------------------------------------------------------------------ Separadores
        public static int Tabs(string id, Rect r, string[] names, int index)
        {
            float w = r.width / names.Length;
            int result = index;
            if (Nav.TabNext) result = (index + 1) % names.Length;
            if (Nav.TabPrev) result = (index - 1 + names.Length) % names.Length;
            Ui.HLine(r.x, r.yMax - 1, r.width, Ui.Line);
            for (int i = 0; i < names.Length; i++)
            {
                var tr = new Rect(r.x + i * w, r.y, w, r.height);
                Track(id + "/" + i, tr);
                bool hover = Ui.Contains(tr, Ui.Mouse);
                if (Clicked(id + "/" + i, hover) && i != index) result = i;
                float h = Ui.Smooth(id + "#h" + i, hover || i == index ? 1f : 0f, 14f);
                Color c = i == index ? Ui.TextMain : Color.Lerp(Ui.TextFaint, Ui.TextDim, h);
                Ui.Text(tr, names[i], 20f, c, Ui.Font.Display, TextAnchor.MiddleCenter, 4f);
                Ui.Text(new Rect(tr.x + 10, tr.y + 6, 30, 16), "0" + (i + 1), 12f, i == index ? Ui.Accent : Ui.TextFaint, Ui.Font.Mono);
            }
            float ux = Ui.Smooth(id + "#u", result, 14f);
            Ui.Fill(new Rect(r.x + ux * w + 18f, r.yMax - 3f, w - 36f, 3f), Ui.Accent);
            if (result != index) Ui.SoundTick();
            return result;
        }

        // ------------------------------------------------------------------ Linha de definição (rótulo à esquerda, controlo à direita)
        private static float RowBegin(string id, Rect r, string label, string hint, out int nav, out bool focused, out bool hover)
        {
            Track(id, r);
            nav = Nav.Register();
            hover = Ui.Contains(r, Ui.Mouse);
            Nav.HoverFocus(nav, hover);
            focused = Nav.Focus == nav;
            float h = Ui.Smooth(id + "#h", focused || hover ? 1f : 0f, 16f);
            Ui.Fill(r, Ui.A(Ui.PanelHi, 0.55f * h));
            Ui.Fill(new Rect(r.x, r.y, 3f, r.height), Ui.A(Ui.Accent, h));
            Ui.Text(new Rect(r.x + 24f, r.y, r.width * 0.45f, hint == null ? r.height : r.height * 0.62f), label, 22f, Ui.TextMain, Ui.Font.Body);
            if (hint != null) Ui.Text(new Rect(r.x + 24f, r.y + r.height * 0.52f, r.width * 0.5f, r.height * 0.4f), hint, 14f, Ui.TextFaint, Ui.Font.Mono);
            Ui.HLine(r.x, r.yMax, r.width, Ui.A(Ui.Line, 0.6f));
            return h;
        }

        public static float Slider(string id, Rect r, string label, float value, string hint = null)
        {
            float h = RowBegin(id, r, label, hint, out int nav, out bool focused, out bool hover);
            var track = new Rect(r.x + r.width * 0.48f, r.center.y - 2f, r.width * 0.4f, 4f);
            var hit = new Rect(track.x - 10f, r.y, track.width + 20f, r.height);
            float v = value;

            if (Ui.MousePressed && Ui.Contains(hit, Ui.Mouse)) _dragId = id;
            if (_dragId == id)
            {
                if (Ui.MouseDown) v = Mathf.Clamp01((Ui.Mouse.x - Ui.Offset.x - track.x) / track.width);
                else _dragId = null;
            }
            if (focused && Nav.X != 0) v = Mathf.Clamp01(Mathf.Round((v + Nav.X * 0.05f) * 20f) / 20f);

            Ui.Fill(track, Ui.Line);
            Ui.Fill(new Rect(track.x, track.y, track.width * v, track.height), Ui.Accent);
            // marcas a cada 10 %
            for (int i = 0; i <= 10; i++) Ui.VLine(track.x + track.width * i / 10f, track.yMax + 6f, i % 5 == 0 ? 6f : 3f, Ui.A(Ui.LineHi, 0.8f));
            float kx = track.x + track.width * v;
            float ks = 14f + 4f * h;
            Ui.Fill(new Rect(kx - ks / 2f, track.center.y - ks / 2f, ks, ks), _dragId == id ? Ui.TextMain : Ui.Accent);
            Ui.Frame(new Rect(kx - ks / 2f - 3f, track.center.y - ks / 2f - 3f, ks + 6f, ks + 6f), Ui.A(Ui.Accent, 0.35f * h));
            Ui.Text(new Rect(track.xMax + 18f, r.y, 70f, r.height), Mathf.RoundToInt(v * 100f) + "%", 18f, Ui.TextDim, Ui.Font.Mono, TextAnchor.MiddleRight);

            if (Mathf.Abs(Mathf.Round(v * 20f) - Mathf.Round(value * 20f)) > 0.5f) Ui.SoundTick();
            return v;
        }

        /// <summary>Seletor ‹ valor › (devolve -1, 0 ou +1).</summary>
        public static int Selector(string id, Rect r, string label, string valueText, string hint = null, bool canPrev = true, bool canNext = true)
        {
            float h = RowBegin(id, r, label, hint, out int nav, out bool focused, out bool hover);
            var box = new Rect(r.x + r.width * 0.48f, r.center.y - 20f, r.width * 0.4f + 88f, 40f);
            var left = new Rect(box.x, box.y, 40f, 40f);
            var right = new Rect(box.xMax - 40f, box.y, 40f, 40f);
            int delta = 0;
            bool hl = Ui.Contains(left, Ui.Mouse), hr = Ui.Contains(right, Ui.Mouse);
            if (Clicked(id + "<", hl) && canPrev) delta = -1;
            if (Clicked(id + ">", hr) && canNext) delta = 1;
            if (focused && Nav.X != 0 && (Nav.X < 0 ? canPrev : canNext)) delta = Nav.X;

            Ui.Frame(box, Color.Lerp(Ui.Line, Ui.LineHi, h));
            Ui.IconAt(new Rect(left.x + 11f - (hl ? 3f : 0f), left.y + 11f, 18f, 18f), Ui.Icon.ArrowLeft, canPrev ? (hl ? Ui.Accent : Ui.TextDim) : Ui.A(Ui.TextFaint, 0.4f));
            Ui.IconAt(new Rect(right.x + 11f + (hr ? 3f : 0f), right.y + 11f, 18f, 18f), Ui.Icon.ArrowRight, canNext ? (hr ? Ui.Accent : Ui.TextDim) : Ui.A(Ui.TextFaint, 0.4f));
            float pulse = Ui.Smooth(id + "#p", 0f, 10f);
            if (delta != 0) { Ui.Smooth(id + "#p", 1f, 1000f); Ui.SoundTick(); }
            Ui.Text(new Rect(box.x + 44f, box.y, box.width - 88f, box.height), valueText, 19f,
                Color.Lerp(Ui.TextMain, Ui.Accent, pulse), Ui.Font.Display, TextAnchor.MiddleCenter, 1.5f);
            Track(id + "<", left);
            Track(id + ">", right);
            return delta;
        }

        public static bool Toggle(string id, Rect r, string label, bool value, string hint = null)
        {
            float h = RowBegin(id, r, label, hint, out int nav, out bool focused, out bool hover);
            var sw = new Rect(r.x + r.width * 0.48f, r.center.y - 14f, 64f, 28f);
            bool v = value;
            if (Clicked(id, hover) || Nav.ConsumeActivate(nav) || (focused && Nav.X != 0)) { v = !v; Ui.SoundTick(); }
            float k = Ui.Smooth(id + "#k", v ? 1f : 0f, 18f);
            Ui.Fill(sw, Color.Lerp(Ui.Line, Ui.AccentDim, k));
            Ui.Frame(sw, Color.Lerp(Ui.LineHi, Ui.Accent, k));
            Ui.Fill(new Rect(sw.x + 4f + k * (sw.width - 28f), sw.y + 4f, 20f, 20f), Color.Lerp(Ui.TextDim, Ui.Accent, k));
            Ui.Text(new Rect(sw.xMax + 18f, r.y, 200f, r.height), v ? "LIGADO" : "DESLIGADO", 16f, v ? Ui.TextMain : Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 1f);
            return v;
        }

        // ------------------------------------------------------------------ Elementos estáticos
        public static void KeyCap(Rect r, string text, float size = 16f)
        {
            Ui.Fill(r, Ui.A(Ui.PanelHi, 0.95f));
            Ui.Frame(r, Ui.LineHi);
            Ui.Fill(new Rect(r.x, r.yMax - 2f, r.width, 2f), Ui.Line);
            Ui.Text(r, text, size, Ui.TextMain, Ui.Font.Mono, TextAnchor.MiddleCenter);
        }

        public static void Chip(Rect r, string text, Color c, bool filled = false)
        {
            if (filled) Ui.Fill(r, Ui.A(c, 0.18f));
            Ui.Frame(r, Ui.A(c, 0.85f));
            Ui.Text(r, text, 13f, c, Ui.Font.Mono, TextAnchor.MiddleCenter, 1.5f);
        }

        public static void Stars(Rect r, int filled, int total = 3, Color? on = null)
        {
            float size = r.height;
            float gap = (r.width - size * total) / Mathf.Max(1, total - 1);
            for (int i = 0; i < total; i++)
            {
                var sr = new Rect(r.x + i * (size + gap), r.y, size, size);
                if (i < filled) Ui.IconAt(sr, Ui.Icon.Star, on ?? Ui.Accent);
                else Ui.IconAt(sr, Ui.Icon.StarOutline, Ui.TextFaint);
            }
        }

        /// <summary>Barra segmentada (progresso, vida).</summary>
        public static void Segments(Rect r, float value, int segments, Color on, Color off, float gap = 3f)
        {
            float w = (r.width - gap * (segments - 1)) / segments;
            for (int i = 0; i < segments; i++)
            {
                float k = Mathf.Clamp01(value * segments - i);
                var sr = new Rect(r.x + i * (w + gap), r.y, w, r.height);
                Ui.Fill(sr, off);
                if (k > 0f) Ui.Fill(new Rect(sr.x, sr.y, sr.width * k, sr.height), on);
            }
        }

        /// <summary>Título de secção: "// TEXTO" com linha.</summary>
        public static void SectionLabel(float x, float y, float w, string text)
        {
            Ui.Text(new Rect(x, y, w, 20f), "// " + text, 14f, Ui.TextFaint, Ui.Font.Mono, TextAnchor.MiddleLeft, 1.5f);
            float tw = Ui.TextWidth("// " + text, 14f, Ui.Font.Mono, 1.5f);
            Ui.HLine(x + tw + 14f, y + 10f, w - tw - 14f, Ui.A(Ui.Line, 0.8f));
        }
    }
}
