using AulaFSM.Player;
using UnityEngine;

namespace AulaFSM.Visuals
{
    /// <summary>
    /// Indicador de movimento no chão, discreto e tático:
    ///  - clique: um anel fino expande-se e desvanece no destino;
    ///  - destino: anel fino + marcas segmentadas a rodar devagar + ponto central; desaparece suavemente à chegada;
    ///  - percurso: linha fina tracejada que "flui" para o destino, forte logo após o clique e depois quase invisível;
    ///  - destino válido (branco), percurso interrompido por obstáculos (âmbar + marca no ponto pedido),
    ///    destino inacessível (cruz vermelha que desvanece);
    ///  - a perseguir um guarda: anel de mira vermelho por baixo dele.
    /// Tudo são malhas planas não iluminadas, sem partículas.
    /// </summary>
    public class PathVisual : MonoBehaviour
    {
        public PlayerController player;

        private static readonly Color Neutral = new Color(0.9f, 0.93f, 0.96f);
        private static readonly Color Amber = new Color(0.95f, 0.7f, 0.24f);
        private static readonly Color Red = new Color(0.95f, 0.33f, 0.24f);

        private const float Height = 0.045f;
        private const float DashPeriod = 0.45f;

        private LineRenderer _line;
        private Material _lineMat;
        private Part _ring, _ticks, _dot, _pulse, _cross, _blockMark, _chase;
        private float _lastFeedback = -1f;
        private float _destAlpha, _lineBoost, _dashOffset;
        private Vector3 _destPos;
        private float _crossBorn = -99f, _pulseBorn = -99f;
        private Vector3 _crossPos, _pulsePos;
        private Color _pulseColor = Neutral, _crossColor = Red;
        private readonly Vector3[] _points = new Vector3[64];

        /// <summary>Peça plana: malha + material próprio (cor/alfa animados).</summary>
        private class Part
        {
            public Transform T;
            public Material M;
            public void Set(Color c, float a)
            {
                var col = new Color(c.r, c.g, c.b, a);
                M.color = col;
                if (M.HasProperty("_BaseColor")) M.SetColor("_BaseColor", col);
                T.gameObject.SetActive(a > 0.005f);
            }
        }

        private Part MakePart(string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var p = new Part { T = go.transform, M = MeshUtil.FlatMaterial(Neutral) };
            r.sharedMaterial = p.M;
            p.Set(Neutral, 0f);
            return p;
        }

        private void Start()
        {
            _ring = MakePart("DestRing", MeshUtil.Ring(0.3f, 0.325f, 48));
            _ticks = MakePart("DestTicks", MeshUtil.Ring(0.42f, 0.445f, 48, 4, 0.55f));
            _dot = MakePart("DestDot", MeshUtil.Disc(0.045f, 16));
            _pulse = MakePart("ClickPulse", MeshUtil.Ring(0.96f, 1f, 48));
            _cross = MakePart("Unreachable", MeshUtil.Cross(0.22f, 0.018f));
            _blockMark = MakePart("BlockedMark", MeshUtil.Ring(0.18f, 0.2f, 32, 2, 0.4f));
            _chase = MakePart("ChaseRing", MeshUtil.Ring(0.72f, 0.75f, 64, 6, 0.3f));

            // linha do percurso: fita plana (alinhada com o chão) e tracejada
            var lineGo = new GameObject("PathLine");
            lineGo.transform.SetParent(transform, false);
            lineGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _line = lineGo.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.alignment = LineAlignment.TransformZ;
            _line.widthMultiplier = 0.035f;
            _line.numCornerVertices = 4;
            _line.numCapVertices = 2;
            _line.textureMode = LineTextureMode.Stretch;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _lineMat = MeshUtil.FlatMaterial(Color.white);
            var dash = DashTexture();
            _lineMat.mainTexture = dash;
            if (_lineMat.HasProperty("_BaseMap")) _lineMat.SetTexture("_BaseMap", dash);
            _line.sharedMaterial = _lineMat;
            _line.positionCount = 0;
        }

        private static Texture2D DashTexture()
        {
            const int w = 64;
            var t = new Texture2D(w, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float a = Mathf.Clamp01(Mathf.Min(u, 0.55f - u) * 20f); // traço de 55% com pontas suaves
                for (int y = 0; y < 4; y++) t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            t.Apply();
            return t;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, Height, v.z);

        private void LateUpdate()
        {
            if (player == null) return;
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            bool alive = !player.Health.IsDead;
            bool moving = alive && player.HasMoveInput;
            bool chasing = moving && player.ChaseTarget != null;
            var fb = player.LastPath;

            // ---- Novo destino pedido (clique): pulso / cruz
            if (fb.Time != _lastFeedback)
            {
                _lastFeedback = fb.Time;
                if (fb.FromClick)
                {
                    _lineBoost = 1f;
                    if (fb.Result == PlayerController.PathResult.Unreachable)
                    {
                        _crossBorn = now; _crossPos = Flat(fb.Requested); _crossColor = Red;
                    }
                    else
                    {
                        _pulseBorn = now; _pulsePos = Flat(fb.Reachable);
                        _pulseColor = fb.Result == PlayerController.PathResult.Partial ? Amber : Neutral;
                        if (fb.Result == PlayerController.PathResult.Partial) { _crossBorn = now; _crossPos = Flat(fb.Requested); _crossColor = Amber; }
                    }
                }
            }

            // ---- Pulso do clique (anel que expande e desvanece)
            float pk = (now - _pulseBorn) / 0.42f;
            if (pk >= 0f && pk < 1f)
            {
                float e = 1f - (1f - pk) * (1f - pk);
                _pulse.T.position = _pulsePos;
                _pulse.T.localScale = Vector3.one * Mathf.Lerp(0.12f, 0.62f, e);
                _pulse.Set(_pulseColor, 0.75f * (1f - pk));
            }
            else _pulse.Set(_pulseColor, 0f);

            // ---- Cruz: destino inacessível (vermelho) ou ponto pedido atrás de um obstáculo (âmbar)
            float ck = (now - _crossBorn) / 1.1f;
            if (ck >= 0f && ck < 1f)
            {
                _cross.T.position = _crossPos;
                _cross.T.localScale = Vector3.one * Mathf.Lerp(0.8f, 1f, Mathf.Min(1f, ck * 5f));
                _cross.Set(_crossColor, 0.85f * (1f - ck * ck));
            }
            else _cross.Set(_crossColor, 0f);

            // ---- Marcador do destino
            bool partial = fb.Result == PlayerController.PathResult.Partial;
            Color destColor = partial ? Amber : Neutral;
            if (moving && !chasing) _destPos = Flat(player.Destination);
            _destAlpha = Mathf.MoveTowards(_destAlpha, moving && !chasing ? 1f : 0f, dt / (moving ? 0.15f : 0.3f));
            float appear = _destAlpha * _destAlpha;
            float scale = Mathf.Lerp(0.7f, 1f, appear);
            float breathe = 1f + 0.04f * Mathf.Sin(now * 4f);
            _ring.T.position = _ticks.T.position = _dot.T.position = _blockMark.T.position = _destPos;
            _ring.T.localScale = Vector3.one * scale * breathe;
            _ticks.T.localScale = Vector3.one * scale;
            _ticks.T.rotation = Quaternion.Euler(0f, now * 40f, 0f);
            _dot.T.localScale = Vector3.one * scale;
            _ring.Set(destColor, 0.8f * appear);
            _ticks.Set(destColor, 0.45f * appear);
            _dot.Set(destColor, 0.9f * appear);
            _blockMark.T.localScale = Vector3.one * 1.9f;
            _blockMark.T.rotation = Quaternion.Euler(0f, 45f, 0f);
            _blockMark.Set(Amber, partial ? 0.5f * appear : 0f);

            // ---- Perseguição: mira por baixo do guarda
            if (chasing)
            {
                _chase.T.position = Flat(player.ChaseTarget.transform.position);
                _chase.T.rotation = Quaternion.Euler(0f, -now * 60f, 0f);
                _chase.Set(Red, 0.75f);
            }
            else _chase.Set(Red, 0f);

            // ---- Linha do percurso
            _lineBoost = Mathf.MoveTowards(_lineBoost, 0f, dt / 1.4f);
            if (!moving) { _line.positionCount = 0; return; }
            int n = 0;
            _points[n++] = Flat(player.transform.position);
            var corners = player.PathCorners;
            for (int i = player.PathCornerIndex; i < corners.Length && n < _points.Length; i++) _points[n++] = Flat(corners[i]);
            // a linha começa um pouco à frente do jogador e acaba antes do anel do destino
            n = Trim(_points, n, 0.55f, 0.36f, out float length);
            if (n < 2 || length < 0.2f) { _line.positionCount = 0; return; }

            _line.positionCount = n;
            _line.SetPositions(_points);
            _dashOffset -= dt * 1.4f / DashPeriod;
            _lineMat.mainTextureScale = new Vector2(length / DashPeriod, 1f);
            _lineMat.mainTextureOffset = new Vector2(_dashOffset, 0f);
            if (_lineMat.HasProperty("_BaseMap"))
            {
                _lineMat.SetTextureScale("_BaseMap", _lineMat.mainTextureScale);
                _lineMat.SetTextureOffset("_BaseMap", _lineMat.mainTextureOffset);
            }

            // forte logo após o clique, depois só uma sugestão (não parece uma linha permanente)
            Color lc = chasing ? Red : partial ? Amber : Neutral;
            float alpha = Mathf.Lerp(0.18f, 0.6f, _lineBoost);
            var c = new Color(lc.r, lc.g, lc.b, alpha);
            _lineMat.color = c;
            if (_lineMat.HasProperty("_BaseColor")) _lineMat.SetColor("_BaseColor", c);
        }

        /// <summary>Corta "start" metros no início e "end" no fim da polilinha. Devolve o novo nº de pontos.</summary>
        private static int Trim(Vector3[] pts, int n, float start, float end, out float length)
        {
            length = 0f;
            for (int i = 1; i < n; i++) length += Vector3.Distance(pts[i - 1], pts[i]);
            if (length <= start + end) return 0;

            // início
            float cut = start;
            int first = 0;
            while (first < n - 1)
            {
                float seg = Vector3.Distance(pts[first], pts[first + 1]);
                if (cut < seg) { pts[first] = Vector3.Lerp(pts[first], pts[first + 1], cut / seg); break; }
                cut -= seg;
                first++;
            }
            if (first > 0) { for (int i = first; i < n; i++) pts[i - first] = pts[i]; n -= first; }

            // fim
            cut = end;
            while (n > 1)
            {
                float seg = Vector3.Distance(pts[n - 2], pts[n - 1]);
                if (cut < seg) { pts[n - 1] = Vector3.Lerp(pts[n - 1], pts[n - 2], cut / seg); break; }
                cut -= seg;
                n--;
            }
            length -= start + end;
            return n;
        }
    }
}
