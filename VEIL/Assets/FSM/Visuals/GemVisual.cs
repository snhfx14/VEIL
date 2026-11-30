using System.Collections.Generic;
using AulaFSM.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AulaFSM.Visuals
{
    /// <summary>
    /// Diamante recolhível: lapidação brilhante (57 facetas, sombreado plano) com o shader de cristal VEIL/Gem
    /// (refração com dispersão, reflexos, "fogo" e cintilação), a flutuar e a rodar devagar, com um halo
    /// discreto no chão e pequenos brilhos ocasionais. Quando o jogador se aproxima sobe um pouco, roda mais
    /// depressa e brilha mais (antecipação); ao ser apanhado voa para o jogador e desfaz-se num anel de luz.
    /// Só visual: a recolha (raio, contagem, objetivos) continua no componente Crystal.
    /// </summary>
    public class GemVisual : MonoBehaviour
    {
        public const float Diameter = 0.56f;
        public static readonly Color GemColor = new Color(0.55f, 0.95f, 1f);

        private Transform _gem, _glow, _glint;
        private Renderer _gemRenderer;
        private Material _glowMat, _glintMat;
        private MaterialPropertyBlock _mpb;
        private PlayerController _player;
        private float _phase, _spin, _near, _nextGlint, _glintT = -1f, _boostSent = -1f;
        private Vector3 _glintLocal;

        private static Mesh _mesh;
        private static Material _gemMaterial;
        private static Texture2D _glowTex, _starTex;
        private static int _opaqueFlagFrame = -1;
        private static readonly int BoostId = Shader.PropertyToID("_Boost");

        // ================================================================== Construção
        public static GameObject Build(Transform parent, Vector3 position)
        {
            var root = new GameObject("Crystal");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.AddComponent<GemVisual>().Create();
            return root;
        }

        private void Create()
        {
            _phase = Random.value * 10f;
            _spin = Random.value * 360f;
            _nextGlint = Time.time + Random.Range(0.5f, 2.5f);

            _gem = new GameObject("Diamond").transform;
            _gem.SetParent(transform, false);
            _gem.localScale = Vector3.one * (Diameter * 0.5f);
            _gem.gameObject.AddComponent<MeshFilter>().sharedMesh = DiamondMesh();
            _gemRenderer = _gem.gameObject.AddComponent<MeshRenderer>();
            _gemRenderer.sharedMaterial = GemMaterial;
            _gemRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _gemRenderer.receiveShadows = false;
            _gemRenderer.lightProbeUsage = LightProbeUsage.Off;

            // Halo no chão (o diamante está 1 m acima do chão)
            _glow = new GameObject("Glow").transform;
            _glow.SetParent(transform, false);
            _glow.localPosition = new Vector3(0f, 0.03f - transform.position.y, 0f);   // chão a y = 0
            _glow.gameObject.AddComponent<MeshFilter>().sharedMesh = MeshUtil.Disc(0.85f, 32);
            var gr = _glow.gameObject.AddComponent<MeshRenderer>();
            _glowMat = Gfx.MakeGlow(new Color(GemColor.r, GemColor.g, GemColor.b, 0.22f), GlowTexture);
            if (_glowMat.HasProperty("_Cull")) _glowMat.SetFloat("_Cull", 0f);
            gr.sharedMaterial = _glowMat;
            gr.shadowCastingMode = ShadowCastingMode.Off;
            gr.receiveShadows = false;

            // Brilho em estrela (aparece de vez em quando numa faceta)
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Glint";
            DestroyImmediate(q.GetComponent<Collider>());
            _glint = q.transform;
            _glint.SetParent(transform, false);
            var qr = q.GetComponent<Renderer>();
            _glintMat = Gfx.MakeGlow(new Color(1f, 1f, 1f, 0.9f), StarTexture);
            qr.sharedMaterial = _glintMat;
            qr.shadowCastingMode = ShadowCastingMode.Off;
            q.SetActive(false);

            _mpb = new MaterialPropertyBlock();
        }

        private void Start() => _player = FindFirstObjectByType<PlayerController>();

        // ================================================================== Animação
        private void Update()
        {
            UpdateOpaqueFlag();
            if (_gem == null) return;
            float dt = Time.deltaTime, t = Time.time + _phase;

            // Antecipação: o jogador está perto
            float nearTarget = 0f;
            if (_player != null && !_player.Health.IsDead)
            {
                Vector3 d = _player.transform.position - transform.position; d.y = 0f;
                nearTarget = Mathf.InverseLerp(3.6f, 1.4f, d.magnitude);
                nearTarget = nearTarget * nearTarget * (3f - 2f * nearTarget);
            }
            _near = Mathf.MoveTowards(_near, nearTarget, dt * 2.5f);

            // Rotação lenta e contínua + flutuar (+ sobe e acelera perto do jogador)
            _spin += (38f + 150f * _near) * dt;
            float bob = Mathf.Sin(t * 1.7f) * 0.07f + 0.12f * _near;
            _gem.localPosition = new Vector3(0f, bob, 0f);
            _gem.localRotation = Quaternion.Euler(Mathf.Sin(t * 0.9f) * 6f + 10f, _spin, Mathf.Cos(t * 0.7f) * 5f);

            float boost = _near * 0.9f;
            if (Mathf.Abs(boost - _boostSent) > 0.01f)
            {
                _boostSent = boost;
                _gemRenderer.GetPropertyBlock(_mpb);
                _mpb.SetFloat(BoostId, boost);
                _gemRenderer.SetPropertyBlock(_mpb);
            }

            // Halo: respira devagar, mais forte perto do jogador; encolhe quando o diamante sobe
            float pulse = 0.18f + 0.05f * Mathf.Sin(t * 1.7f + 1.2f) + 0.16f * _near;
            _glowMat.SetColor("_BaseColor", new Color(GemColor.r, GemColor.g, GemColor.b, pulse));
            _glow.localScale = Vector3.one * (1f - bob * 0.6f);

            UpdateGlint(dt);
        }

        private void UpdateGlint(float dt)
        {
            if (_glintT < 0f)
            {
                if (Time.time < _nextGlint) return;
                _glintT = 0f;
                // ponto na coroa (parte de cima) do diamante
                float a = Random.value * Mathf.PI * 2f;
                _glintLocal = new Vector3(Mathf.Cos(a) * 0.55f, 0.18f + Random.value * 0.12f, Mathf.Sin(a) * 0.55f);
                _glint.gameObject.SetActive(true);
            }
            _glintT += dt / 0.32f;
            if (_glintT >= 1f)
            {
                _glintT = -1f;
                _glint.gameObject.SetActive(false);
                _nextGlint = Time.time + Random.Range(1.2f, 2.8f) / (1f + _near * 2f);
                return;
            }
            var cam = Camera.main;
            _glint.position = _gem.TransformPoint(_glintLocal);
            if (cam != null) _glint.rotation = Quaternion.LookRotation(_glint.position - cam.transform.position, cam.transform.up) * Quaternion.Euler(0f, 0f, _glintT * 60f);
            float s = Mathf.Sin(_glintT * Mathf.PI);
            _glint.localScale = Vector3.one * (0.34f * s * s);
        }

        // ================================================================== Recolha
        /// <summary>Chamado pelo Crystal no momento da recolha: a animação continua num objeto à parte.</summary>
        public void PlayCollect(Transform collector)
        {
            if (_gem == null) return;
            var fx = new GameObject("GemCollectFx");
            fx.transform.position = _gem.position;
            _gem.SetParent(fx.transform, true);
            _glow.SetParent(fx.transform, true);
            fx.AddComponent<GemCollectFx>().Init(_gem, _gemRenderer, _glow, _glowMat, collector, _spin);
            _gem = null;
        }

        // ================================================================== Recursos partilhados
        public static Material GemMaterial
        {
            get
            {
                if (_gemMaterial != null) return _gemMaterial;
                var shader = Shader.Find("VEIL/Gem");
                if (shader != null && shader.isSupported) _gemMaterial = new Material(shader) { name = "VEIL_Gem", enableInstancing = true };
                else
                {
                    // Sem o shader de cristal: material transparente brilhante (nunca cor-de-rosa)
                    _gemMaterial = Gfx.MakeTransparent(new Color(0.45f, 0.95f, 1f, 0.8f));
                    if (_gemMaterial.HasProperty("_Smoothness")) _gemMaterial.SetFloat("_Smoothness", 0.95f);
                    _gemMaterial.EnableKeyword("_EMISSION");
                    if (_gemMaterial.HasProperty("_EmissionColor")) _gemMaterial.SetColor("_EmissionColor", new Color(0.1f, 0.35f, 0.4f));
                }
                return _gemMaterial;
            }
        }

        /// <summary>O shader só usa a cópia do ecrã se o URP a estiver a gerar (PC sim, Mobile não).</summary>
        private static void UpdateOpaqueFlag()
        {
            if (_opaqueFlagFrame == Time.frameCount) return;
            _opaqueFlagFrame = Time.frameCount;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Shader.SetGlobalFloat("_VeilGemOpaqueTexture", urp != null && urp.supportsCameraOpaqueTexture ? 1f : 0f);
        }

        private static Texture2D GlowTexture
        {
            get
            {
                if (_glowTex != null) return _glowTex;
                // o disco tem v = 0 no centro e 1 na borda
                _glowTex = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "GemGlow" };
                for (int y = 0; y < 64; y++)
                {
                    float v = y / 63f;
                    float a = Mathf.Pow(1f - v, 2.2f) * (0.6f + 0.4f * Mathf.Exp(-v * 9f));
                    for (int x = 0; x < 4; x++) _glowTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                _glowTex.Apply();
                return _glowTex;
            }
        }

        private static Texture2D StarTexture
        {
            get
            {
                if (_starTex != null) return _starTex;
                const int N = 64;
                _starTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "GemGlint" };
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float rays = Mathf.Exp(-Mathf.Abs(u) * 40f) * Mathf.Exp(-Mathf.Abs(v) * 2.5f) + Mathf.Exp(-Mathf.Abs(v) * 40f) * Mathf.Exp(-Mathf.Abs(u) * 2.5f);
                    float core = Mathf.Exp(-r * r * 30f);
                    float a = Mathf.Clamp01((rays * 0.9f + core) * Mathf.Clamp01(1f - r));
                    _starTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                _starTex.Apply();
                return _starTex;
            }
        }

        /// <summary>
        /// Lapidação brilhante redonda (proporções clássicas): mesa 56 %, coroa 16 %, rondízio 3 %, pavilhão 43 %.
        /// Mesa (1) + estrelas (8) + bezel (8) + girdle superiores (16) + pavilhão (8) + girdle inferiores (16) = 57 facetas.
        /// Vértices duplicados por triângulo → cada faceta tem a sua normal (arestas nítidas). Raio do rondízio = 1.
        /// </summary>
        public static Mesh DiamondMesh()
        {
            if (_mesh != null) return _mesh;
            const float rt = 0.56f, hc = 0.32f, girdle = 0.05f, pd = 0.86f, rs = 0.78f, rq = 0.24f;
            float gTop = girdle * 0.5f, gBot = -girdle * 0.5f;
            float yTable = gTop + hc;
            float CrownY(float r) => gTop + hc * (1f - r) / (1f - rt);
            float PavY(float r) => gBot - pd * (1f - r);
            Vector3 P(float r, float ang, float y) => new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad) * r, y, Mathf.Sin(ang * Mathf.Deg2Rad) * r);

            var T = new Vector3[8]; var S = new Vector3[8]; var Q = new Vector3[8];
            var Gt = new Vector3[16]; var Gb = new Vector3[16];
            for (int i = 0; i < 8; i++)
            {
                T[i] = P(rt, i * 45f, yTable);
                S[i] = P(rs, (i + 0.5f) * 45f, CrownY(rs));
                Q[i] = P(rq, (i + 0.5f) * 45f, PavY(rq));
            }
            for (int k = 0; k < 16; k++) { Gt[k] = P(1f, k * 22.5f, gTop); Gb[k] = P(1f, k * 22.5f, gBot); }
            Vector3 culet = new Vector3(0f, gBot - pd, 0f);
            Vector3 center = new Vector3(0f, (yTable + culet.y) * 0.5f, 0f);

            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                Vector3 mid = (a + b + c) / 3f;
                // No Unity, Cross(b-a, c-a) aponta para o lado da frente do triângulo: garantir que é para fora
                if (Vector3.Dot(n, mid - center) < 0f) { var t = b; b = c; c = t; n = -n; }
                int i0 = verts.Count;
                verts.Add(a - center); verts.Add(b - center); verts.Add(c - center);
                norms.Add(n); norms.Add(n); norms.Add(n);
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
            }
            int W(int i) => (i % 8 + 8) % 8;
            int W16(int k) => (k % 16 + 16) % 16;

            for (int i = 1; i < 7; i++) Tri(T[0], T[i], T[i + 1]);                 // mesa
            for (int i = 0; i < 8; i++)
            {
                Tri(T[i], T[W(i + 1)], S[i]);                                      // estrela
                Tri(T[i], S[i], Gt[2 * i]); Tri(T[i], Gt[2 * i], S[W(i - 1)]);     // bezel (papagaio)
                Tri(S[i], Gt[2 * i + 1], Gt[2 * i]); Tri(S[i], Gt[W16(2 * i + 2)], Gt[2 * i + 1]);   // girdle superiores
                Tri(Gb[2 * i], Q[i], culet); Tri(Gb[2 * i], culet, Q[W(i - 1)]);   // pavilhão
                Tri(Gb[2 * i], Gb[2 * i + 1], Q[i]); Tri(Gb[2 * i + 1], Gb[W16(2 * i + 2)], Q[i]);   // girdle inferiores
            }
            for (int k = 0; k < 16; k++)                                           // rondízio
            {
                int k2 = W16(k + 1);
                Tri(Gt[k], Gb[k], Gb[k2]); Tri(Gt[k], Gb[k2], Gt[k2]);
            }

            _mesh = new Mesh { name = "VEIL_BrilliantCut" };
            _mesh.SetVertices(verts);
            _mesh.SetNormals(norms);
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateBounds();
            _mesh.UploadMeshData(false);
            return _mesh;
        }
    }

    /// <summary>
    /// Animação de recolha: o diamante cresce e roda depressa, voa para o peito do jogador a encolher e,
    /// ao chegar, solta um anel de luz e alguns estilhaços de cristal. Destrói-se sozinho (~0,8 s).
    /// </summary>
    public class GemCollectFx : MonoBehaviour
    {
        private Transform _gem, _glow, _target, _ring;
        private Renderer _gemRenderer;
        private Material _glowMat, _ringMat;
        private MaterialPropertyBlock _mpb;
        private Vector3 _start, _startScale;
        private float _t, _spin;
        private bool _burst;
        private const float Rise = 0.12f, Fly = 0.30f, RingTime = 0.42f;

        public void Init(Transform gem, Renderer gemRenderer, Transform glow, Material glowMat, Transform target, float spin)
        {
            _gem = gem; _gemRenderer = gemRenderer; _glow = glow; _glowMat = glowMat; _target = target; _spin = spin;
            _start = gem.position;
            _startScale = gem.localScale;
            _mpb = new MaterialPropertyBlock();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _t += dt;
            if (_gem != null)
            {
                _spin += 720f * dt;
                Vector3 dest = _target != null ? _target.position + Vector3.up * 1.2f : _start + Vector3.up;
                if (_t < Rise)
                {
                    float k = _t / Rise;
                    _gem.position = _start + Vector3.up * (0.25f * k);
                    _gem.localScale = _startScale * (1f + 0.3f * Mathf.Sin(k * Mathf.PI * 0.5f));
                }
                else
                {
                    float k = Mathf.Clamp01((_t - Rise) / Fly);
                    float e = k * k * (3f - 2f * k);
                    Vector3 from = _start + Vector3.up * 0.25f;
                    _gem.position = Vector3.Lerp(from, dest, e) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 0.35f);
                    _gem.localScale = _startScale * (1.3f * (1f - e * e));
                    if (k >= 1f) { Burst(dest); Destroy(_gem.gameObject); _gem = null; }
                }
                if (_gem != null)
                {
                    _gem.rotation = Quaternion.Euler(12f, _spin, 0f);
                    _gemRenderer.GetPropertyBlock(_mpb);
                    _mpb.SetFloat("_Boost", 2f * (1f - Mathf.Clamp01((_t - Rise) / Fly)) + 0.6f);
                    _gemRenderer.SetPropertyBlock(_mpb);
                }
            }
            if (_glow != null)
            {
                float a = Mathf.Clamp01(1f - _t / 0.35f);
                _glowMat.SetColor("_BaseColor", new Color(GemVisual.GemColor.r, GemVisual.GemColor.g, GemVisual.GemColor.b, 0.4f * a));
                _glow.localScale = Vector3.one * (1f + _t * 1.5f);
                if (a <= 0f) { Destroy(_glow.gameObject); _glow = null; }
            }
            if (_ring != null)
            {
                float k = Mathf.Clamp01((_t - Rise - Fly) / RingTime);
                float e = 1f - (1f - k) * (1f - k);
                _ring.localScale = Vector3.one * (0.25f + 1.1f * e);
                _ringMat.SetColor("_BaseColor", new Color(0.7f, 1f, 1f, 0.75f * (1f - k)));
                if (k >= 1f) { Destroy(_ring.gameObject); _ring = null; }
            }
            if (_burst && _gem == null && _glow == null && _ring == null) Destroy(gameObject);
        }

        /// <summary>Anel de luz horizontal + estilhaços de cristal discretos.</summary>
        private void Burst(Vector3 at)
        {
            _burst = true;
            var ring = new GameObject("CollectRing");
            ring.transform.position = at;
            ring.AddComponent<MeshFilter>().sharedMesh = MeshUtil.Ring(0.82f, 1f, 48);
            var rr = ring.AddComponent<MeshRenderer>();
            _ringMat = MeshUtil.FlatMaterial(new Color(0.7f, 1f, 1f, 0.75f));
            rr.sharedMaterial = _ringMat;
            rr.shadowCastingMode = ShadowCastingMode.Off;
            _ring = ring.transform;
            _ring.SetParent(transform, true);

            var mesh = GemVisual.DiamondMesh();
            for (int i = 0; i < 7; i++)
            {
                var shard = new GameObject("Shard");
                shard.transform.position = at;
                shard.transform.rotation = Random.rotation;
                shard.transform.localScale = Vector3.one * Random.Range(0.035f, 0.06f);
                shard.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = shard.AddComponent<MeshRenderer>();
                r.sharedMaterial = GemVisual.GemMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                float a = i / 7f * Mathf.PI * 2f + Random.value * 0.6f;
                var vel = new Vector3(Mathf.Cos(a), 0.9f + Random.value * 0.6f, Mathf.Sin(a)) * Random.Range(2.2f, 3.4f);
                shard.AddComponent<FxParticle>().Init(vel, Random.Range(0.45f, 0.7f));
            }
            Gfx.Flash(at, new Color(0.6f, 1f, 1f), 3.5f, 2.2f, 0.18f);
        }
    }
}
