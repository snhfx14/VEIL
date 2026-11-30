using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AulaFSM.UI
{
    /// <summary>
    /// Identidade visual do jogo + primitivas de desenho (IMGUI), partilhadas por TODOS os ecrãs
    /// (menus, pausa, vitória, derrota, HUD).
    ///
    ///  - Coordenadas virtuais: 1080 de altura, a largura acompanha o formato do ecrã (W).
    ///    O texto é desenhado já no tamanho final em píxeis (nítido em qualquer resolução).
    ///  - Paleta: preto / antracite / cinzento + UM destaque (vermelho "sinal" dos lasers).
    ///  - Tipografia do sistema: Bahnschrift (estilo DIN, tática) → Segoe UI → Arial; Consolas para dados.
    ///  - Texturas geradas por código (grão, scanlines, grelha, vinheta, ícones) — sem ficheiros externos.
    /// </summary>
    public static class Ui
    {
        public const float H = 1080f;

        // ------------------------------------------------------------------ Paleta
        public static readonly Color Black = Hex(0x07080A);
        public static readonly Color Anthracite = Hex(0x111317);
        public static readonly Color Panel = Hex(0x16191E);
        public static readonly Color PanelHi = Hex(0x1E2228);
        public static readonly Color Line = Hex(0x2C3138);
        public static readonly Color LineHi = Hex(0x48505A);
        public static readonly Color TextMain = Hex(0xE8EAED);
        public static readonly Color TextDim = Hex(0xB7BDC6);
        public static readonly Color TextFaint = Hex(0x9AA2AD);
        public static readonly Color Accent = Hex(0xF2543D);      // vermelho "sinal" (lasers, REC)
        public static readonly Color AccentDim = Hex(0x7A2A20);
        public static readonly Color Gem = Hex(0x6FE3F2);         // diamantes
        public static readonly Color Ok = Hex(0x8FD19E);          // estado concluído (discreto)
        public static readonly Color Warn = Hex(0xF2B33D);

        public static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        public static Color A(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);
        /// <summary>Escurece/clareia só o RGB (mantém o alfa).</summary>
        public static Color Mul(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

        // ------------------------------------------------------------------ Escala / estado do frame
        /// <summary>Píxeis por unidade virtual.</summary>
        public static float S { get; private set; } = 1f;
        /// <summary>Largura virtual do ecrã.</summary>
        public static float W { get; private set; } = 1920f;
        /// <summary>Opacidade global (transições de ecrã).</summary>
        public static float Alpha = 1f;
        /// <summary>Deslocamento global (animações de entrada/saída).</summary>
        public static Vector2 Offset;
        public static float T => Time.unscaledTime;
        public static float Dt { get; private set; }

        public static Vector2 Mouse { get; private set; }
        public static bool MousePressed { get; private set; }
        public static bool MouseDown { get; private set; }
        public static bool MouseReleased { get; private set; }
        private static int _lastFrame = -1;
        private static float _lastTime;

        /// <summary>Chamado no início de cada OnGUI (Repaint). Atualiza escala e rato (Input System).</summary>
        public static void BeginFrame()
        {
            S = Screen.height / H;
            W = Screen.width / S;
            Alpha = 1f;
            Offset = Vector2.zero;
            if (_lastFrame == Time.frameCount) return;
            _lastFrame = Time.frameCount;
            Dt = Mathf.Clamp(T - _lastTime, 0f, 0.1f);
            _lastTime = T;

            var m = UnityEngine.InputSystem.Mouse.current;
            if (m != null)
            {
                Vector2 p = m.position.ReadValue();
                Mouse = new Vector2(p.x, Screen.height - p.y) / S;
                MousePressed = m.leftButton.wasPressedThisFrame;
                MouseDown = m.leftButton.isPressed;
                MouseReleased = m.leftButton.wasReleasedThisFrame;
            }
            else MousePressed = MouseDown = MouseReleased = false;
            Nav.BeginFrame();
        }

        /// <summary>Converte um retângulo virtual em píxeis de ecrã (com o deslocamento atual).</summary>
        public static Rect R(Rect r) => new Rect((r.x + Offset.x) * S, (r.y + Offset.y) * S, r.width * S, r.height * S);
        public static bool Contains(Rect r, Vector2 p) => new Rect(r.x + Offset.x, r.y + Offset.y, r.width, r.height).Contains(p);

        // ------------------------------------------------------------------ Easing / animação
        public static float Clamp01(float x) => Mathf.Clamp01(x);
        public static float EaseOut(float x) { x = Mathf.Clamp01(x); return 1f - (1f - x) * (1f - x) * (1f - x); }
        public static float EaseInOut(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        public static float Back(float x) { x = Mathf.Clamp01(x); const float c = 1.6f; return 1f + (c + 1f) * Mathf.Pow(x - 1f, 3) + c * Mathf.Pow(x - 1f, 2); }

        /// <summary>Progresso 0..1 de uma entrada escalonada (stagger) a partir de "start".</summary>
        public static float Enter(float since, int index, float delay = 0.045f, float duration = 0.35f) =>
            EaseOut((since - index * delay) / duration);

        private static readonly Dictionary<string, float> Anim = new Dictionary<string, float>();

        /// <summary>Valor que persegue "target" suavemente (hover, seleção…), guardado por id.</summary>
        public static float Smooth(string id, float target, float speed = 12f)
        {
            Anim.TryGetValue(id, out float v);
            v = Mathf.Lerp(v, target, 1f - Mathf.Exp(-speed * Dt));
            if (Mathf.Abs(v - target) < 0.001f) v = target;
            Anim[id] = v;
            return v;
        }

        // ------------------------------------------------------------------ Texturas geradas
        private static Texture2D _white, _grain, _scan, _grid, _vignette, _glow, _hGrad;

        public static Texture2D White => _white != null ? _white : (_white = Texture2D.whiteTexture);

        private static Texture2D NewTex(int w, int h, TextureWrapMode wrap, FilterMode filter = FilterMode.Bilinear)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = wrap, filterMode = filter, hideFlags = HideFlags.DontSave };
            return t;
        }

        public static Texture2D Grain
        {
            get
            {
                if (_grain != null) return _grain;
                _grain = NewTex(128, 128, TextureWrapMode.Repeat, FilterMode.Point);
                var rng = new System.Random(7);
                var px = new Color[128 * 128];
                for (int i = 0; i < px.Length; i++) { float v = (float)rng.NextDouble(); px[i] = new Color(v, v, v, 1f); }
                _grain.SetPixels(px); _grain.Apply();
                return _grain;
            }
        }

        public static Texture2D Scanlines
        {
            get
            {
                if (_scan != null) return _scan;
                _scan = NewTex(1, 4, TextureWrapMode.Repeat, FilterMode.Point);
                _scan.SetPixels(new[] { new Color(0, 0, 0, 0.0f), new Color(0, 0, 0, 0.0f), new Color(0, 0, 0, 0.55f), new Color(0, 0, 0, 0.25f) });
                _scan.Apply();
                return _scan;
            }
        }

        public static Texture2D Grid
        {
            get
            {
                if (_grid != null) return _grid;
                const int n = 64;
                _grid = NewTex(n, n, TextureWrapMode.Repeat, FilterMode.Point);
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool major = x == 0 || y == 0;
                    bool dot = (x % 16 == 0) && (y % 16 == 0);
                    px[y * n + x] = new Color(1, 1, 1, major ? 1f : dot ? 0.6f : 0f);
                }
                _grid.SetPixels(px); _grid.Apply();
                return _grid;
            }
        }

        public static Texture2D Vignette
        {
            get
            {
                if (_vignette != null) return _vignette;
                const int n = 128;
                _vignette = NewTex(n, n, TextureWrapMode.Clamp);
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(u * u * 0.8f + v * v);
                    px[y * n + x] = new Color(0, 0, 0, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 0.45f) / 0.85f)));
                }
                _vignette.SetPixels(px); _vignette.Apply();
                return _vignette;
            }
        }

        public static Texture2D Glow
        {
            get
            {
                if (_glow != null) return _glow;
                const int n = 128;
                _glow = NewTex(n, n, TextureWrapMode.Clamp);
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                    px[y * n + x] = new Color(1, 1, 1, d * d * d);
                }
                _glow.SetPixels(px); _glow.Apply();
                return _glow;
            }
        }

        /// <summary>Gradiente horizontal (alfa 1 → 0, da esquerda para a direita).</summary>
        public static Texture2D HGradient
        {
            get
            {
                if (_hGrad != null) return _hGrad;
                _hGrad = NewTex(256, 1, TextureWrapMode.Clamp);
                for (int x = 0; x < 256; x++) _hGrad.SetPixel(x, 0, new Color(1, 1, 1, 1f - EaseInOut(x / 255f)));
                _hGrad.Apply();
                return _hGrad;
            }
        }

        // ------------------------------------------------------------------ Ícones (SDF rasterizado)
        public enum Icon { Lock, Check, Diamond, Clock, Target, Eye, Star, StarOutline, ArrowLeft, ArrowRight, Skull, Bars, Card, Doc, Bolt, Exit, Terminal }
        private static readonly Dictionary<Icon, Texture2D> Icons = new Dictionary<Icon, Texture2D>();

        public static Texture2D GetIcon(Icon icon)
        {
            if (Icons.TryGetValue(icon, out var t) && t != null) return t;
            const int n = 64;
            t = NewTex(n, n, TextureWrapMode.Clamp);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // coordenadas -1..1, y para cima
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float d = IconSdf(icon, u, v);              // < 0 dentro (em unidades -1..1)
                float a = Mathf.Clamp01(0.5f - d * n * 0.5f);
                px[y * n + x] = new Color(1, 1, 1, a);
            }
            t.SetPixels(px); t.Apply();
            Icons[icon] = t;
            return t;
        }

        private static float Seg(float px, float py, float ax, float ay, float bx, float by)
        {
            float pax = px - ax, pay = py - ay, bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static float Box(float u, float v, float cx, float cy, float hx, float hy)
        {
            float dx = Mathf.Abs(u - cx) - hx, dy = Mathf.Abs(v - cy) - hy;
            float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        private static float Star(float u, float v, float r)
        {
            float ang = Mathf.Atan2(v, u) - Mathf.PI / 2f;
            float k = Mathf.Abs(Mathf.Repeat(ang / (2f * Mathf.PI / 5f), 1f) - 0.5f) * 2f;
            float edge = Mathf.Lerp(0.42f, 0.95f, k * k) * r;
            return Mathf.Sqrt(u * u + v * v) - edge;
        }

        private static float IconSdf(Icon icon, float u, float v)
        {
            const float w = 0.09f; // espessura das linhas
            switch (icon)
            {
                case Icon.Lock:
                {
                    float body = Box(u, v, 0f, -0.28f, 0.58f, 0.42f);
                    float arc = Mathf.Abs(Mathf.Sqrt(u * u + (v - 0.18f) * (v - 0.18f)) - 0.34f) - w;
                    if (v < 0.18f) arc = Mathf.Min(Seg(u, v, -0.34f, 0.18f, -0.34f, -0.1f), Seg(u, v, 0.34f, 0.18f, 0.34f, -0.1f)) - w;
                    float hole = Box(u, v, 0f, -0.3f, 0.07f, 0.14f);
                    return Mathf.Max(Mathf.Min(body, arc), -hole);
                }
                case Icon.Check: return Mathf.Min(Seg(u, v, -0.6f, 0f, -0.2f, -0.42f), Seg(u, v, -0.2f, -0.42f, 0.62f, 0.45f)) - w * 1.3f;
                case Icon.Diamond: return (Mathf.Abs(u) * 1.25f + Mathf.Abs(v)) - 0.9f;
                case Icon.Clock:
                {
                    float ring = Mathf.Abs(Mathf.Sqrt(u * u + v * v) - 0.78f) - w;
                    float hands = Mathf.Min(Seg(u, v, 0f, 0f, 0f, 0.5f), Seg(u, v, 0f, 0f, 0.38f, 0f)) - w;
                    return Mathf.Min(ring, hands);
                }
                case Icon.Target:
                {
                    float ring = Mathf.Abs(Mathf.Sqrt(u * u + v * v) - 0.55f) - w * 0.8f;
                    float ticks = Mathf.Min(Mathf.Min(Seg(u, v, 0f, 0.62f, 0f, 0.98f), Seg(u, v, 0f, -0.62f, 0f, -0.98f)),
                                            Mathf.Min(Seg(u, v, 0.62f, 0f, 0.98f, 0f), Seg(u, v, -0.62f, 0f, -0.98f, 0f))) - w * 0.8f;
                    float dot = Mathf.Sqrt(u * u + v * v) - 0.13f;
                    return Mathf.Min(Mathf.Min(ring, ticks), dot);
                }
                case Icon.Eye:
                {
                    float lid = Mathf.Abs(Mathf.Sqrt(u * u * 0.55f + v * v * 2.2f) - 0.62f) - w * 0.8f;
                    float pupil = Mathf.Sqrt(u * u + v * v) - 0.22f;
                    return Mathf.Min(lid, pupil);
                }
                case Icon.Star: return Star(u, v, 0.98f);
                case Icon.StarOutline: return Mathf.Abs(Star(u, v, 0.9f)) - 0.06f;
                case Icon.ArrowLeft: return Mathf.Min(Seg(u, v, 0.25f, 0.55f, -0.3f, 0f), Seg(u, v, -0.3f, 0f, 0.25f, -0.55f)) - w * 1.2f;
                case Icon.ArrowRight: return Mathf.Min(Seg(u, v, -0.25f, 0.55f, 0.3f, 0f), Seg(u, v, 0.3f, 0f, -0.25f, -0.55f)) - w * 1.2f;
                case Icon.Skull:
                {
                    float head = Mathf.Sqrt(u * u + (v - 0.12f) * (v - 0.12f)) - 0.62f;
                    float jaw = Box(u, v, 0f, -0.52f, 0.34f, 0.2f);
                    float eyes = Mathf.Min(Mathf.Sqrt((u - 0.25f) * (u - 0.25f) + (v - 0.08f) * (v - 0.08f)) - 0.15f,
                                           Mathf.Sqrt((u + 0.25f) * (u + 0.25f) + (v - 0.08f) * (v - 0.08f)) - 0.15f);
                    return Mathf.Max(Mathf.Min(head, jaw), -eyes);
                }
                case Icon.Bars:
                    return Mathf.Min(Mathf.Min(Box(u, v, -0.5f, -0.45f, 0.12f, 0.3f), Box(u, v, 0f, -0.2f, 0.12f, 0.55f)), Box(u, v, 0.5f, 0.05f, 0.12f, 0.8f));
                case Icon.Card:
                {
                    float card = Mathf.Abs(Box(u, v, 0f, 0f, 0.85f, 0.55f)) - w * 0.8f;
                    float chip = Box(u, v, -0.4f, 0.05f, 0.18f, 0.15f);
                    float stripe = Box(u, v, 0.25f, -0.25f, 0.4f, 0.06f);
                    return Mathf.Min(card, Mathf.Min(chip, stripe));
                }
                case Icon.Doc:
                {
                    float page = Mathf.Abs(Box(u, v, 0f, 0f, 0.55f, 0.8f)) - w * 0.8f;
                    float lines = Mathf.Min(Mathf.Min(Box(u, v, 0f, 0.3f, 0.3f, 0.05f), Box(u, v, 0f, 0f, 0.3f, 0.05f)), Box(u, v, -0.08f, -0.3f, 0.22f, 0.05f));
                    return Mathf.Min(page, lines);
                }
                case Icon.Bolt:
                    return Mathf.Min(Mathf.Min(Seg(u, v, 0.25f, 0.85f, -0.25f, 0.02f), Seg(u, v, -0.25f, 0.02f, 0.25f, 0.02f)), Seg(u, v, 0.25f, 0.02f, -0.2f, -0.85f)) - w * 1.3f;
                case Icon.Exit:
                {
                    float frame = Mathf.Min(Mathf.Min(Seg(u, v, -0.7f, -0.8f, -0.7f, 0.8f), Seg(u, v, -0.7f, 0.8f, 0.2f, 0.8f)), Seg(u, v, -0.7f, -0.8f, 0.2f, -0.8f)) - w;
                    float arrow = Mathf.Min(Mathf.Min(Seg(u, v, -0.2f, 0f, 0.8f, 0f), Seg(u, v, 0.8f, 0f, 0.45f, 0.35f)), Seg(u, v, 0.8f, 0f, 0.45f, -0.35f)) - w * 1.1f;
                    return Mathf.Min(frame, arrow);
                }
                case Icon.Terminal:
                {
                    float screen = Mathf.Abs(Box(u, v, 0f, 0.15f, 0.85f, 0.55f)) - w * 0.8f;
                    float prompt = Mathf.Min(Seg(u, v, -0.5f, 0.35f, -0.25f, 0.15f), Seg(u, v, -0.25f, 0.15f, -0.5f, -0.05f)) - w * 0.8f;
                    float cursor = Box(u, v, 0.05f, -0.05f, 0.2f, 0.05f);
                    float stand = Box(u, v, 0f, -0.75f, 0.4f, 0.06f);
                    return Mathf.Min(Mathf.Min(screen, prompt), Mathf.Min(cursor, stand));
                }
            }
            return 1f;
        }

        // ------------------------------------------------------------------ Tipografia
        public enum Font { Display, Body, Light, Mono }
        private static readonly Dictionary<Font, UnityEngine.Font> Fonts = new Dictionary<Font, UnityEngine.Font>();
        private static readonly Dictionary<Font, GUIStyle> Styles = new Dictionary<Font, GUIStyle>();
        private static HashSet<string> _osFonts;
        public static string FontReport { get; private set; } = "";

        private static UnityEngine.Font Pick(params string[] names)
        {
            if (_osFonts == null)
            {
                _osFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try { foreach (var n in UnityEngine.Font.GetOSInstalledFontNames()) _osFonts.Add(n); } catch { /* plataforma sem lista */ }
            }
            foreach (var n in names)
                if (_osFonts.Contains(n))
                {
                    FontReport += n + "; ";
                    return UnityEngine.Font.CreateDynamicFontFromOSFont(n, 32);
                }
            FontReport += "(predefinida); ";
            return null;
        }

        public static GUIStyle Style(Font f)
        {
            if (Styles.TryGetValue(f, out var st) && st != null) return st;
            if (!Fonts.ContainsKey(f))
            {
                switch (f)
                {
                    case Font.Display: Fonts[f] = Pick("Bahnschrift SemiBold SemiConden", "Bahnschrift SemiBold", "Bahnschrift", "Segoe UI Semibold", "Arial"); break;
                    case Font.Body: Fonts[f] = Pick("Bahnschrift", "Segoe UI", "Arial"); break;
                    case Font.Light: Fonts[f] = Pick("Bahnschrift Light", "Bahnschrift SemiLight", "Segoe UI Light", "Bahnschrift", "Segoe UI", "Arial"); break;
                    default: Fonts[f] = Pick("Consolas", "Cascadia Mono", "Lucida Console", "Courier New"); break;
                }
            }
            st = new GUIStyle(GUI.skin.label)
            {
                font = Fonts[f],
                wordWrap = false,
                clipping = TextClipping.Overflow,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
            Styles[f] = st;
            return st;
        }

        /// <summary>Texto (tamanho em unidades virtuais). tracking = espaçamento extra entre letras.</summary>
        public static void Text(Rect r, string text, float size, Color color, Font font = Font.Body,
            TextAnchor anchor = TextAnchor.MiddleLeft, float tracking = 0f, bool wrap = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            var st = Style(font);
            st.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * S));
            st.alignment = anchor;
            st.wordWrap = wrap;
            st.normal.textColor = A(color, Alpha);
            if (tracking <= 0.01f || wrap)
            {
                GUI.Label(R(r), text, st);
                return;
            }

            // Espaçamento entre letras: desenha letra a letra
            float total = 0f;
            var widths = new float[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                widths[i] = st.CalcSize(new GUIContent(text[i].ToString())).x / S;
                total += widths[i] + (i < text.Length - 1 ? tracking : 0f);
            }
            float x = r.x;
            int col = (int)anchor % 3;
            if (col == 1) x = r.x + (r.width - total) / 2f;
            else if (col == 2) x = r.xMax - total;
            var align = anchor - col; // mesma linha, alinhado à esquerda
            st.alignment = align;
            for (int i = 0; i < text.Length; i++)
            {
                GUI.Label(R(new Rect(x, r.y, widths[i] + 4f, r.height)), text[i].ToString(), st);
                x += widths[i] + tracking;
            }
        }

        public static float TextWidth(string text, float size, Font font = Font.Body, float tracking = 0f)
        {
            var st = Style(font);
            st.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * S));
            float w = st.CalcSize(new GUIContent(text)).x / S;
            return w + tracking * Mathf.Max(0, text.Length - 1);
        }

        // ------------------------------------------------------------------ Formas
        public static void Fill(Rect r, Color c)
        {
            if (c.a <= 0f) return;
            GUI.DrawTexture(R(r), White, ScaleMode.StretchToFill, true, 0f, A(c, Alpha), 0f, 0f);
        }

        public static void Tex(Rect r, Texture tex, Color c)
        {
            if (tex == null || c.a <= 0f) return;
            GUI.DrawTexture(R(r), tex, ScaleMode.StretchToFill, true, 0f, A(c, Alpha), 0f, 0f);
        }

        public static void IconAt(Rect r, Icon icon, Color c) => Tex(r, GetIcon(icon), c);

        /// <summary>Contorno de 1 px (ou "t" unidades).</summary>
        public static void Frame(Rect r, Color c, float t = 1f)
        {
            float tt = Mathf.Max(t, 1f / S);
            Fill(new Rect(r.x, r.y, r.width, tt), c);
            Fill(new Rect(r.x, r.yMax - tt, r.width, tt), c);
            Fill(new Rect(r.x, r.y + tt, tt, r.height - 2 * tt), c);
            Fill(new Rect(r.xMax - tt, r.y + tt, tt, r.height - 2 * tt), c);
        }

        /// <summary>Cantos em L (estilo mira / vigilância).</summary>
        public static void Brackets(Rect r, Color c, float len = 18f, float t = 2f)
        {
            Fill(new Rect(r.x, r.y, len, t), c); Fill(new Rect(r.x, r.y, t, len), c);
            Fill(new Rect(r.xMax - len, r.y, len, t), c); Fill(new Rect(r.xMax - t, r.y, t, len), c);
            Fill(new Rect(r.x, r.yMax - t, len, t), c); Fill(new Rect(r.x, r.yMax - len, t, len), c);
            Fill(new Rect(r.xMax - len, r.yMax - t, len, t), c); Fill(new Rect(r.xMax - t, r.yMax - len, t, len), c);
        }

        public static void HLine(float x, float y, float w, Color c, float t = 1f) => Fill(new Rect(x, y, w, Mathf.Max(t, 1f / S)), c);
        public static void VLine(float x, float y, float h, Color c, float t = 1f) => Fill(new Rect(x, y, Mathf.Max(t, 1f / S), h), c);

        /// <summary>Linha tracejada horizontal.</summary>
        public static void Dashed(float x, float y, float w, Color c, float dash = 6f, float gap = 5f)
        {
            for (float p = 0; p < w; p += dash + gap) HLine(x + p, y, Mathf.Min(dash, w - p), c);
        }

        /// <summary>Painel base: fundo antracite translúcido + contorno fino + cantos de destaque.</summary>
        public static void PanelBox(Rect r, float opacity = 0.92f, bool brackets = true)
        {
            Fill(r, A(Panel, opacity));
            Frame(r, Line);
            if (brackets) Brackets(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), LineHi, 14f, 2f);
        }

        // ------------------------------------------------------------------ Camadas de ambiente
        /// <summary>Grão de filme animado + scanlines + vinheta (por cima de tudo, muito discreto).</summary>
        public static void Atmosphere(float grain = 0.05f, float scan = 0.35f, float vignette = 0.85f)
        {
            var full = new Rect(-Offset.x, -Offset.y, W, H);
            if (vignette > 0f) Tex(full, Vignette, new Color(0, 0, 0, vignette));
            var old = GUI.color;
            if (scan > 0f)
            {
                // scanlines de 3 px reais (independentes da resolução)
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01(scan) * 0.4f * Alpha); // discretas: não podem apagar o texto pequeno
                GUI.DrawTextureWithTexCoords(R(full), Scanlines, new Rect(0, 0, 1, Screen.height / 3f));
            }
            if (grain > 0f)
            {
                GUI.color = new Color(1, 1, 1, grain * Alpha);
                float ox = UnityEngine.Random.value, oy = UnityEngine.Random.value;
                GUI.DrawTextureWithTexCoords(R(full), Grain, new Rect(ox, oy, Screen.width / 256f, Screen.height / 256f));
            }
            GUI.color = old;
        }

        /// <summary>Grelha tática discreta numa área.</summary>
        public static void GridArea(Rect r, float alpha = 0.05f, float cell = 64f)
        {
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha * Alpha);
            float ox = (r.x % cell) / cell, oy = (r.y % cell) / cell;
            GUI.DrawTextureWithTexCoords(R(r), Grid, new Rect(ox, oy, r.width / cell, r.height / cell));
            GUI.color = old;
        }

        // ------------------------------------------------------------------ Sons da interface
        public static void SoundHover() => Visuals.Sfx.Play(Visuals.Sfx.UiHover, 0.35f, 1f, 0.03f);
        public static void SoundConfirm() => Visuals.Sfx.Play(Visuals.Sfx.UiConfirm, 0.55f, 1f, 0f);
        public static void SoundBack() => Visuals.Sfx.Play(Visuals.Sfx.UiBack, 0.5f, 1f, 0f);
        public static void SoundTick() => Visuals.Sfx.Play(Visuals.Sfx.UiHover, 0.5f, 1.25f, 0f);
    }
}
