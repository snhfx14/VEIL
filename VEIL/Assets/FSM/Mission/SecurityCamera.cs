using AulaFSM.Enemy;
using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Câmara de segurança num poste: varre um setor, tem campo de visão próprio (desenhado no chão)
    /// e deteção progressiva como os guardas. Quando deteta o jogador dá o alarme: o alerta da zona sobe,
    /// os guardas próximos recebem a posição por rádio e a deteção conta para a classificação.
    /// Desliga-se num terminal, com um corte de energia, ou à mão (junto ao poste, sem ser visto).
    /// </summary>
    public class SecurityCamera : Interactable
    {
        public float range = 9f;
        public float fov = 56f;
        public float sweep = 42f;
        public float sweepPeriod = 7f;
        public float detectTime = 0.9f;
        public float alarmRadius = 22f;
        public float alarmCooldown = 6f;
        public float headHeight = 2.7f;

        public bool Disabled { get; private set; }
        public float Awareness { get; private set; }
        public bool SeesPlayer { get; private set; }

        private Transform _head;
        private Renderer _led;
        private Light _ledLight;
        private float _baseYaw, _lastAlarm = -99f, _phase;
        private Mesh _mesh;
        private Vector3[] _verts;
        private MeshRenderer _coneRenderer;
        private Transform _cone;
        private Collider[] _ownColliders;
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private const int Segments = 18;

        public override ObjectiveType ObjectiveKind => ObjectiveType.DisableCameras;
        public override string Verb => "DESLIGAR";
        public override float HoldTime => 1.6f;
        public override int AnimationType => 2;
        public override Vector3 MarkerPoint => transform.position + Vector3.up * (headHeight + 0.6f);

        public Vector3 HeadPosition => _head != null ? _head.position : transform.position + Vector3.up * headHeight;

        private void Start()
        {
            _ownColliders = GetComponentsInChildren<Collider>();
            _phase = Random.value * 10f;
            // Aponta para a direção mais aberta (a que tem mais espaço livre à frente)
            float best = -1f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward;
                float d = FreeDistance(transform.position + Vector3.up, dir, 14f);
                if (d > best) { best = d; _baseYaw = i * 90f; }
            }
        }

        private float FreeDistance(Vector3 origin, Vector3 dir, float max)
        {
            int n = Physics.RaycastNonAlloc(origin, dir, _hits, max, ~0, QueryTriggerInteraction.Ignore);
            float best = max;
            for (int i = 0; i < n; i++)
            {
                var c = _hits[i].collider;
                if (IsOwn(c) || EnemyAI.IsGuardCollider(c) || c.GetComponentInParent<PlayerController>() != null) continue;
                best = Mathf.Min(best, _hits[i].distance);
            }
            return best;
        }

        private bool IsOwn(Collider c)
        {
            if (_ownColliders == null) return false;
            foreach (var o in _ownColliders) if (o == c) return true;
            return false;
        }

        private void Update()
        {
            if (Disabled)
            {
                // cabeça cai ligeiramente e o LED apaga-se
                _head.localRotation = Quaternion.Slerp(_head.localRotation, Quaternion.Euler(35f, _head.localEulerAngles.y, 0f), Time.deltaTime * 3f);
                return;
            }

            float yaw = _baseYaw + Mathf.Sin((Time.time + _phase) * 2f * Mathf.PI / sweepPeriod) * sweep;
            _head.rotation = Quaternion.Euler(18f, yaw, 0f);

            var gm = GameManager.Instance;
            var player = gm != null ? gm.Player : null;
            bool active = gm != null && gm.IsPlaying && player != null && !player.Health.IsDead;
            SeesPlayer = active && CanSee(player, yaw);
            if (SeesPlayer)
            {
                float dist = Vector3.Distance(transform.position, player.transform.position);
                float rate = (1f + 1.5f * (1f - Mathf.Clamp01(dist / range))) / detectTime;
                Awareness = Mathf.Min(1f, Awareness + rate * Time.deltaTime);
                if (Awareness >= 1f && Time.time - _lastAlarm > alarmCooldown) Alarm(player);
            }
            else Awareness = Mathf.Max(0f, Awareness - 0.5f * Time.deltaTime);

            // LED: verde a vigiar, âmbar a desconfiar, vermelho no alarme
            Color c = Time.time - _lastAlarm < 2f ? new Color(1f, 0.2f, 0.15f) : Color.Lerp(new Color(0.35f, 1f, 0.5f), new Color(1f, 0.7f, 0.15f), Awareness);
            SetLed(c, 1.2f + Awareness);
        }

        private void LateUpdate() => UpdateCone();

        private bool CanSee(PlayerController player, float yaw)
        {
            Vector3 eye = HeadPosition;
            Vector3 target = player.transform.position + Vector3.up * 1.1f;
            Vector3 to = target - eye;
            Vector3 flat = new Vector3(to.x, 0f, to.z);
            if (flat.magnitude > range) return false;
            if (Vector3.Angle(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, flat) > fov * 0.5f) return false;

            int n = Physics.RaycastNonAlloc(eye, to.normalized, _hits, to.magnitude + 0.3f, ~0, QueryTriggerInteraction.Ignore);
            float closest = float.MaxValue;
            Collider first = null;
            for (int i = 0; i < n; i++)
            {
                var c = _hits[i].collider;
                if (IsOwn(c) || EnemyAI.IsGuardCollider(c)) continue;
                if (_hits[i].distance < closest) { closest = _hits[i].distance; first = c; }
            }
            return first != null && first.GetComponentInParent<PlayerController>() == player;
        }

        private void Alarm(PlayerController player)
        {
            _lastAlarm = Time.time;
            Vector3 pos = player.transform.position;
            GuardSquad.RaiseAlarm(pos, alarmRadius);
            GameManager.Instance?.RegisterDetected();
            Sfx.Play(Sfx.Alert, 0.7f, 1.25f, 0f);
            Popups.Show(transform.position + Vector3.up * 3.3f, "CÂMARA: INTRUSO!", new Color(1f, 0.3f, 0.25f), 26);
        }

        // ------------------------------------------------------------------ Desligar
        public override bool CanStart(PlayerController player, out string reason)
        {
            reason = Disabled ? "JÁ ESTÁ DESLIGADA" : null;
            return !Disabled;
        }

        protected override void OnCompleted(PlayerController player) => Disable("MANUAL");

        public void Disable(string reason)
        {
            if (Disabled) return;
            Disabled = true;
            Completed = true;
            Awareness = 0f;
            SeesPlayer = false;
            SetLed(Color.black, 0f);
            if (_cone != null) _cone.gameObject.SetActive(false);
            Gfx.Burst(HeadPosition, new Color(1f, 0.8f, 0.4f), 6, 2.5f, 0.06f);
            Popups.Show(transform.position + Vector3.up * 3.3f, "CÂMARA DESLIGADA", new Color(0.6f, 0.9f, 1f), 22);
            ReportObjective();
        }

        private void SetLed(Color c, float intensity)
        {
            if (_led != null)
            {
                var m = _led.material;
                m.color = c;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            }
            if (_ledLight != null) { _ledLight.color = c; _ledLight.intensity = intensity; }
        }

        // ------------------------------------------------------------------ Campo de visão no chão
        private void UpdateCone()
        {
            if (_cone == null || Disabled) return;
            float yaw = _head.eulerAngles.y;
            _cone.position = new Vector3(transform.position.x, 0.04f, transform.position.z);
            _cone.rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 origin = transform.position + Vector3.up * 1f;
            _verts[0] = Vector3.zero;
            for (int i = 0; i <= Segments; i++)
            {
                float a = Mathf.Lerp(-fov * 0.5f, fov * 0.5f, i / (float)Segments);
                Vector3 local = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                _verts[i + 1] = local * FreeDistance(origin, _cone.rotation * local, range);
            }
            _mesh.vertices = _verts;
            _mesh.RecalculateBounds();
            Color c = Color.Lerp(new Color(0.4f, 0.8f, 1f, 0.1f), new Color(1f, 0.3f, 0.2f, 0.28f), Awareness);
            var mat = _coneRenderer.material;
            mat.color = c;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }

        // ------------------------------------------------------------------ Construção (poste + cabeça)
        public static SecurityCamera Create(Transform parent, Vector3 cell, PropDef def)
        {
            var root = new GameObject("SecurityCamera");
            root.transform.SetParent(parent, false);
            root.transform.position = cell;

            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.4f, 0f);
            col.size = new Vector3(0.4f, 2.8f, 0.4f);

            Color metal = new Color(0.26f, 0.28f, 0.31f), dark = new Color(0.1f, 0.1f, 0.12f);
            Gfx.Part(PrimitiveType.Cylinder, "Base", root.transform, new Vector3(0f, 0.05f, 0f), new Vector3(0.6f, 0.05f, 0.6f), dark);
            Gfx.Part(PrimitiveType.Cylinder, "Pole", root.transform, new Vector3(0f, 1.35f, 0f), new Vector3(0.14f, 1.35f, 0.14f), metal);

            var head = new GameObject("Head").transform;
            head.SetParent(root.transform, false);
            head.localPosition = new Vector3(0f, 2.7f, 0f);
            Gfx.Part(PrimitiveType.Cube, "Body", head, new Vector3(0f, 0f, 0.12f), new Vector3(0.3f, 0.26f, 0.55f), new Color(0.85f, 0.86f, 0.88f));
            Gfx.Part(PrimitiveType.Cube, "Hood", head, new Vector3(0f, 0.16f, 0.18f), new Vector3(0.36f, 0.05f, 0.65f), dark, outline: false);
            Gfx.Part(PrimitiveType.Cylinder, "Lens", head, new Vector3(0f, 0f, 0.41f), new Vector3(0.18f, 0.03f, 0.18f), dark, euler: new Vector3(90f, 0f, 0f), outline: false);
            var led = Gfx.Part(PrimitiveType.Sphere, "Led", head, new Vector3(0.1f, 0.09f, 0.4f), Vector3.one * 0.06f, Color.white, outline: false);
            var ledR = led.GetComponent<Renderer>();
            ledR.material = Gfx.MakeGlow(new Color(0.35f, 1f, 0.5f));

            var lightGo = new GameObject("LedLight");
            lightGo.transform.SetParent(head, false);
            lightGo.transform.localPosition = new Vector3(0f, 0f, 0.5f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 1.8f;
            light.shadows = LightShadows.None;

            // cone de visão (malha dinâmica no chão)
            var cone = new GameObject("CameraCone");
            cone.transform.SetParent(parent, false);
            var mesh = new Mesh { name = "CameraCone" };
            mesh.MarkDynamic();
            var verts = new Vector3[Segments + 2];
            var tris = new int[Segments * 3];
            for (int i = 0; i < Segments; i++) { tris[i * 3] = 0; tris[i * 3 + 1] = i + 1; tris[i * 3 + 2] = i + 2; }
            mesh.vertices = verts;
            mesh.triangles = tris;
            cone.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = cone.AddComponent<MeshRenderer>();
            mr.material = Gfx.MakeGlow(new Color(0.4f, 0.8f, 1f, 0.1f));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var cam = root.AddComponent<SecurityCamera>();
            cam._head = head;
            cam._led = ledR;
            cam._ledLight = light;
            cam._cone = cone.transform;
            cam._mesh = mesh;
            cam._verts = verts;
            cam._coneRenderer = mr;
            cam.interactRadius = 1.6f;
            cam.Configure(def, "CÂMARA");
            return cam;
        }
    }
}
