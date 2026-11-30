using System.Collections.Generic;
using AulaFSM.Enemy;
using AulaFSM.Mission;
using AulaFSM.Player;
using AulaFSM.Visuals;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace AulaFSM
{
    /// <summary>
    /// Constrói o nível atual a partir do mapa em texto (ver Levels.cs):
    /// chão, caixas, muros, NavMesh, jogador, guardas, diamantes, câmara, luz, HUD e menus.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class DemoBootstrap : MonoBehaviour
    {
        private const float Cell = 2f;           // cada carácter do mapa = 2x2 metros
        private const float CrateHeight = 1.6f;
        private const float LowCrateHeight = 0.75f; // abaixo da linha dos olhos dos guardas
        private const string FloorName = "Floor";

        // Jogador (CharacterController) e NavMesh — os valores têm de ser coerentes entre si
        private const float PlayerHeight = 2f;
        private const float PlayerRadius = 0.45f;
        private const float PlayerSkinWidth = 0.08f;
        // O chão é totalmente plano: não há degraus para subir. Com o stepOffset antigo (0,3 m) o
        // CharacterController "saltava" 38–45 cm para a aresta das caixas baixas (0,75 m) quando se encostava a elas
        // (medido pela validação automática) — parecia que passava por cima. Um degrau mínimo elimina isso.
        private const float PlayerStepOffset = 0.02f;
        private const float NavAgentRadius = PlayerRadius + PlayerSkinWidth + 0.07f; // 0,6 m: o caminho nunca roça as caixas
        private const float NavStepHeight = 0.02f;  // = stepOffset: o NavMesh nunca pede uma subida que o jogador não faça

        // ------------------------------------------------------------------ Arranque automático
        // Garante que o jogo arranca em QUALQUER cena (ex.: SampleScene), mesmo sem o objeto na cena.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterAutoStart()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            if (FindFirstObjectByType<DemoBootstrap>() != null) return;
            new GameObject("FSM Demo (auto)").AddComponent<DemoBootstrap>();
        }

        // ------------------------------------------------------------------

        private int _cols, _rows;
        private Vector3 _playerSpawn;
        private readonly List<(Vector3 pos, GuardType type)> _guardSpawns = new List<(Vector3, GuardType)>();
        private readonly List<Vector3> _gemSpawns = new List<Vector3>();
        // Objetos da missão por ler (as portas só são criadas depois do NavMesh, porque o "recortam")
        private readonly List<(char ch, int col, int row, string key)> _missionCells = new List<(char, int, int, string)>();
        private MissionDef _mission;

        private void Awake()
        {
            LevelManager.EnsureInit();
            var data = LevelManager.Current;
            Random.InitState(2011 + LevelManager.CurrentLevel * 97);
            GuardSquad.Reset(); // alerta da zona e cadáveres começam do zero em cada nível
            _mission = data.Mission ?? new MissionDef();
            var missionManager = new GameObject("Mission").AddComponent<MissionManager>();

            var level = BuildLevel(data);
            SpawnMissionProps(level.transform, beforeNavMesh: true);   // terminais, câmaras, equipamentos (obstáculos)
            BakeNavMesh(level);
            SpawnMissionProps(level.transform, beforeNavMesh: false);  // portas, cartões, informação, saída

            var player = SpawnPlayer(_playerSpawn);
            foreach (var g in _gemSpawns)
            {
                var gem = GemVisual.Build(transform, g + Vector3.up);
                gem.AddComponent<Crystal>();
                AddPointLight(gem.transform, Vector3.zero, new Color(0.3f, 1f, 1f), 2.8f, 1.6f); // luz suave do diamante
            }
            for (int i = 0; i < _guardSpawns.Count; i++)
            {
                var guard = SpawnEnemy(player, _guardSpawns[i].pos, _guardSpawns[i].type, MakePatrolRoute(data, i, _guardSpawns[i].pos), data);
                ApplyGuardRole(guard, _mission.Guard(i));
            }
            missionManager.Init(_mission);

            new GameObject("GameManager").AddComponent<GameManager>();
            new GameObject("GameHUD").AddComponent<GameHUD>();
            new GameObject("MissionHUD").AddComponent<MissionHUD>();
            new GameObject("MenuUI").AddComponent<MenuUI>();
            new GameObject("PathVisual").AddComponent<PathVisual>().player = player;
            SetupCameraAndLight(player.transform, new Vector2(_cols * Cell / 2f, _rows * Cell / 2f));
        }

        // ------------------------------------------------------------------ Nível a partir do mapa

        private Vector3 CellToWorld(int col, int row)
        {
            float x = (col - (_cols - 1) * 0.5f) * Cell;
            float z = ((_rows - 1) * 0.5f - row) * Cell;
            return new Vector3(x, 0f, z);
        }

        private GameObject BuildLevel(LevelData data)
        {
            var level = new GameObject("Level");
            _rows = data.Map.Length;
            _cols = 0;
            foreach (var row in data.Map) _cols = Mathf.Max(_cols, row.Length);

            float sizeX = _cols * Cell, sizeZ = _rows * Cell;
            char defaultZone = string.IsNullOrEmpty(data.DefaultZone) ? 'w' : data.DefaultZone[0];
            var rooms = data.ParseRooms();
            LevelLayout.Init(_cols, _rows, defaultZone, data.DefaultZoneName, rooms);

            // Chão dividido em blocos de 4x4 m (cada bloco só é iluminado pelas luzes próximas → funciona com muitas luzes).
            // O pavimento base depende da zona por omissão; cada sala tem o seu pavimento por cima (sem colisor).
            const float chunk = 4f;
            int cx = Mathf.CeilToInt((sizeX + 3f) / chunk), cz = Mathf.CeilToInt((sizeZ + 3f) / chunk);
            var floorMat = FloorMaterial(defaultZone, chunk);
            for (int ix = 0; ix < cx; ix++)
            for (int iz = 0; iz < cz; iz++)
            {
                var tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tile.name = "Floor";
                tile.transform.SetParent(level.transform);
                tile.transform.position = new Vector3((ix - (cx - 1) * 0.5f) * chunk, -0.5f, (iz - (cz - 1) * 0.5f) * chunk);
                tile.transform.localScale = new Vector3(chunk, 1f, chunk);
                tile.GetComponent<Renderer>().sharedMaterial = floorMat;
                tile.isStatic = true;
            }

            // Muros exteriores de tijolo
            float hx = sizeX / 2f + 0.75f, hz = sizeZ / 2f + 0.75f;
            BrickWall(level.transform, 0f, hz, sizeX + 3f, 1.5f);
            BrickWall(level.transform, 0f, -hz, sizeX + 3f, 1.5f);
            BrickWall(level.transform, hx, 0f, 1.5f, sizeZ);
            BrickWall(level.transform, -hx, 0f, 1.5f, sizeZ);

            // Pavimento e iluminação de cada sala
            foreach (var room in LevelLayout.Rooms) RoomDressing(level.transform, room);
            AmbientLights(level.transform, defaultZone);

            // Ler o mapa carácter a carácter
            var rng = new System.Random(LevelManager.CurrentLevel * 7919 + 13);
            _playerSpawn = Vector3.zero;
            _guardSpawns.Clear();
            _gemSpawns.Clear();
            _missionCells.Clear();
            var counters = new Dictionary<char, int>();
            for (int r = 0; r < _rows; r++)
            {
                string line = data.Map[r];
                for (int c = 0; c < _cols; c++)
                {
                    char ch = c < line.Length ? line[c] : '.';
                    Vector3 p = CellToWorld(c, r);
                    switch (ch)
                    {
                        case '#':
                            float h = Random.value < 0.25f ? CrateHeight * 1.25f : CrateHeight;
                            Crate(level.transform, p, new Vector3(Cell, h, Cell), 0f);
                            break;
                        case 'B':
                            Crate(level.transform, p, new Vector3(Cell, 2f, Cell), 0f);
                            Crate(level.transform, p + new Vector3(0.1f, 2f, -0.1f), new Vector3(1.2f, 1.2f, 1.2f), Random.Range(-20f, 20f), collider: false);
                            break;
                        case 'o':
                            // Caixas baixas: bloqueiam a passagem mas NÃO a visão (zona de pouca cobertura)
                            Crate(level.transform, p, new Vector3(Cell * 0.9f, LowCrateHeight, Cell * 0.9f), Random.Range(-6f, 6f));
                            break;
                        // ---- Estrutura e mobiliário (ver PropFactory)
                        case 'W': PropFactory.Wall(level.transform, p, ZoneAt(c, r)); break;
                        case 'Y': PropFactory.Pillar(level.transform, p); break;
                        case 'U': PropFactory.Shelving(level.transform, p, rng); break;
                        case 'N': PropFactory.Container(level.transform, p, (c / 2 + r / 2 * 3) % 4); break;
                        case 'V': PropFactory.Vehicle(level.transform, p, ZoneAt(c, r), rng); break;
                        case 'R': PropFactory.ServerRack(level.transform, p, rng); break;
                        case 'A': PropFactory.Archive(level.transform, p, ZoneAt(c, r)); break;
                        case 'Q': PropFactory.ElectricalCabinet(level.transform, p, rng); break;
                        case 'J': PropFactory.Desk(level.transform, p, ZoneAt(c, r), rng); break;
                        case 'M': PropFactory.Console(level.transform, p, rng); break;
                        case 'L': PropFactory.LabBench(level.transform, p, rng); break;
                        case 'P': _playerSpawn = p; break;
                        case 'G': _gemSpawns.Add(p); break;
                        case 'T': case 'C': case 'D': case 'K': case 'X': case 'I': case 'Z':
                            counters.TryGetValue(ch, out int n);
                            counters[ch] = n + 1;
                            _missionCells.Add((ch, c, r, $"{ch}{n}")); // T0, T1, D0…
                            break;
                        default:
                            if (LevelData.TryGetGuardType(ch, out var type)) _guardSpawns.Add((p, type));
                            break;
                    }
                }
            }
            return level;
        }

        // ------------------------------------------------------------------ Objetos da missão

        /// <summary>Carácter do mapa (fora do mapa conta como parede).</summary>
        private char MapAt(int col, int row)
        {
            var map = LevelManager.Current.Map;
            if (row < 0 || row >= map.Length || col < 0 || col >= _cols) return '#';
            return col < map[row].Length ? map[row][col] : '.';
        }

        private bool IsSolid(int col, int row) => "#BoTCXDWYUNVRAQJML".IndexOf(MapAt(col, row)) >= 0;

        private static char ZoneAt(int col, int row) => LevelLayout.RoomAt(LevelLayout.CellToWorld(col, row)).Zone;

        // ------------------------------------------------------------------ Ambiente das salas

        /// <summary>Pavimento de cada tipo de zona.</summary>
        private static Material FloorMaterial(char zone, float tileMeters)
        {
            Texture tex;
            Color tint = Color.white;
            float tiles = tileMeters / 2f;
            switch (zone)
            {
                case 'w': case 'b': tex = ProceduralTextures.Concrete; break;
                case 'p': tex = ProceduralTextures.Concrete; tint = new Color(0.85f, 0.83f, 0.78f); break;
                case 'd': case 'y': case 'x': tex = ProceduralTextures.Asphalt; tiles = tileMeters / 4f; break;
                case 's': case 'e': case 'v': case 'm': tex = ProceduralTextures.Grating; break;
                case 'c': case 'o': case 'r': tex = ProceduralTextures.Carpet; tint = zone == 'c' ? new Color(0.75f, 0.85f, 0.95f) : zone == 'r' ? new Color(1f, 0.92f, 0.85f) : Color.white; break;
                case 'l': tex = ProceduralTextures.LabTile; break;
                default: tex = ProceduralTextures.Floor; break; // corredores e arquivos: mosaico
            }
            return PropFactory.Mat(tint, tex, new Vector2(tiles, tiles), zone == 'l' || zone == 's' ? 0.35f : 0.12f);
        }

        /// <summary>Cor da luz ambiente de cada zona (identidade visual da sala).</summary>
        private static Color ZoneLight(char zone)
        {
            switch (zone)
            {
                case 'w': return new Color(1f, 0.78f, 0.5f);
                case 'd': case 'y': return new Color(1f, 0.72f, 0.45f);
                case 'p': return new Color(1f, 0.85f, 0.62f);
                case 's': case 'v': return new Color(0.4f, 0.72f, 1f);
                case 'c': return new Color(0.45f, 0.8f, 1f);
                case 'o': case 'r': return new Color(1f, 0.9f, 0.76f);
                case 'a': return new Color(0.95f, 0.88f, 0.7f);
                case 'e': return new Color(1f, 0.62f, 0.3f);
                case 'l': return new Color(0.85f, 0.95f, 1f);
                case 'm': return new Color(0.55f, 1f, 0.7f);
                case 'b': return new Color(0.9f, 0.84f, 0.68f);
                case 'x': return new Color(0.5f, 1f, 0.62f);
                default: return new Color(0.82f, 0.86f, 0.95f);
            }
        }

        /// <summary>Pavimento próprio da sala (por cima do chão base) e luzes de teto com a cor da zona.</summary>
        private static void RoomDressing(Transform parent, LevelLayout.RoomInfo room)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.name = "RoomFloor";
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.transform.SetParent(parent, false);
            floor.transform.position = room.Center + Vector3.up * 0.004f;
            floor.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            floor.transform.localScale = new Vector3(room.Size.x, room.Size.y, 1f);
            var mat = new Material(FloorMaterial(room.Zone, 4f));
            Vector2 tiling = new Vector2(room.Size.x / 4f, room.Size.y / 4f) * (room.Zone == 'd' || room.Zone == 'y' || room.Zone == 'x' ? 0.5f : 1f);
            mat.mainTextureScale = tiling;
            if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", tiling);
            floor.GetComponent<Renderer>().sharedMaterial = mat;
            floor.isStatic = true;

            // Luzes de teto: uma por cada ~40 m² (máx. 3), na cor da zona
            int count = Mathf.Clamp(Mathf.RoundToInt(room.Size.x * room.Size.y / 40f), 1, 3);
            bool wide = room.Size.x >= room.Size.y;
            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) / count - 0.5f;
                Vector3 offset = wide ? new Vector3(t * room.Size.x, 0f, 0f) : new Vector3(0f, 0f, t * room.Size.y);
                var light = AddPointLight(parent, room.Center + offset + Vector3.up * 3.2f, ZoneLight(room.Zone),
                    Mathf.Max(room.Size.x, room.Size.y) / count * 0.9f + 3f, room.Zone == 'x' ? 2.2f : 1.5f);
                light.name = "RoomLight";
            }
        }

        /// <summary>Luzes fracas espalhadas pelas áreas comuns (fora das salas).</summary>
        private void AmbientLights(Transform parent, char zone)
        {
            const float spacing = 12f;
            int nx = Mathf.Max(1, Mathf.RoundToInt(_cols * Cell / spacing)), nz = Mathf.Max(1, Mathf.RoundToInt(_rows * Cell / spacing));
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                {
                    var p = new Vector3((ix + 0.5f - nx * 0.5f) * spacing, 3.4f, (iz + 0.5f - nz * 0.5f) * spacing);
                    if (LevelLayout.RoomAt(p).Name != LevelLayout.DefaultName) continue; // as salas têm a sua luz
                    AddPointLight(parent, p, ZoneLight(zone), spacing * 0.85f, 0.9f).name = "AreaLight";
                }
        }

        /// <summary>
        /// Cria os objetos interativos a partir do mapa (T C D K X I Z) com a configuração da missão.
        /// Os que são obstáculos físicos entram no NavMesh; as portas são criadas depois (recortam-no).
        /// </summary>
        private void SpawnMissionProps(Transform parent, bool beforeNavMesh)
        {
            foreach (var (ch, col, row, key) in _missionCells)
            {
                Vector3 p = CellToWorld(col, row);
                var def = _mission.Prop(key) ?? new PropDef(key);
                bool obstacle = ch == 'T' || ch == 'C' || ch == 'X';
                if (obstacle != beforeNavMesh) continue;
                switch (ch)
                {
                    case 'T':
                        // o utilizador fica do lado aberto; o monitor vira-se para ele
                        HackTerminal.Create(parent, p, def, -OpenDirection(col, row));
                        break;
                    case 'C':
                        var cam = SecurityCamera.Create(parent, p, def);
                        var lvl = LevelManager.Current;
                        cam.range = lvl.CameraRange;
                        cam.detectTime = lvl.CameraDetectTime;
                        cam.alarmRadius *= lvl.RadioRange;
                        break;
                    case 'X': SabotageTarget.Create(parent, p, def); break;
                    case 'D':
                        // passagem no eixo Z quando há paredes à esquerda/direita
                        bool alongX = IsSolid(col - 1, row) || IsSolid(col + 1, row);
                        SecurityDoor.Create(parent, p, def, alongX);
                        break;
                    case 'K': Keycard.Create(parent, p, def); break;
                    case 'I': IntelItem.Create(parent, p, def); break;
                    case 'Z': ExtractionZone.Create(parent, p, def); break;
                }
            }
        }

        /// <summary>Direção (mundo) para o vizinho livre com mais espaço à frente.</summary>
        private Vector3 OpenDirection(int col, int row)
        {
            var dirs = new[] { (0, 1, Vector3.back), (0, -1, Vector3.forward), (1, 0, Vector3.right), (-1, 0, Vector3.left) };
            Vector3 best = Vector3.back;
            int bestFree = -1;
            foreach (var (dc, dr, world) in dirs)
            {
                int free = 0;
                while (free < 4 && !IsSolid(col + dc * (free + 1), row + dr * (free + 1))) free++;
                if (free > bestFree) { bestFree = free; best = world; }
            }
            return best;
        }

        /// <summary>Papel do guarda nesta missão: portador de cartão, alvo de alto valor…</summary>
        private static void ApplyGuardRole(EnemyAI guard, GuardRoleDef role)
        {
            if (guard == null || role == null) return;
            guard.KeycardId = role.keycard ?? "";
            guard.TargetTag = role.targetTag ?? "";
            guard.RoleLabel = role.label ?? "";
            if (!string.IsNullOrEmpty(guard.KeycardId))
            {
                // cartão visível à cintura (pista visual para o jogador atento)
                // preso ao pivô do corpo (anca) para acompanhar a animação
                var model = guard.transform.Find("Model");
                var body = model != null ? model.Find("Body") : null;
                Transform parent = body != null ? body : model != null ? model : guard.transform;
                Vector3 pos = body != null ? new Vector3(0.3f, 0.85f - CharacterFactory.HipHeight, -0.12f) : new Vector3(0.3f, 0.85f, -0.12f);
                var card = Gfx.Part(PrimitiveType.Cube, "Keycard", parent, pos,
                    new Vector3(0.05f, 0.2f, 0.14f), new Color(1f, 0.72f, 0.2f), outlineWidth: 0.01f);
                card.GetComponent<Renderer>().material = Gfx.MakeGlow(new Color(1f, 0.72f, 0.2f));
            }
        }

        private void BrickWall(Transform parent, float x, float z, float sx, float sz)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Wall";
            go.transform.SetParent(parent);
            go.transform.position = new Vector3(x, 1.25f, z);
            go.transform.localScale = new Vector3(sx, 2.5f, sz);
            float length = Mathf.Max(sx, sz);
            go.GetComponent<Renderer>().material = Gfx.Make(Color.white, ProceduralTextures.Wall, new Vector2(length / 2.5f, 1f));
            go.isStatic = true;
        }

        private void Crate(Transform parent, Vector3 basePos, Vector3 size, float yaw, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Crate";
            go.transform.SetParent(parent);
            go.transform.position = basePos + Vector3.up * (size.y * 0.5f);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            var tex = Random.value < 0.5f ? ProceduralTextures.Crate : ProceduralTextures.CrateDark;
            go.GetComponent<Renderer>().material = Gfx.Make(Color.white, tex);
            if (!collider) DestroyImmediate(go.GetComponent<Collider>());
            Gfx.AddOutline(go, PrimitiveType.Cube, 0.03f);
            go.isStatic = true;
        }

        /// <summary>
        /// Constrói o NavMesh SINCRONIZADO com a física:
        ///  - só o chão é caminhável; caixas e muros são obstáculos "Not Walkable"
        ///    (antes o NavMesh criava zonas caminháveis em cima das caixas);
        ///  - altura de degrau (agentClimb) igual ao stepOffset do jogador e muito menor do que as caixas baixas
        ///    (antes era 0,75 m = altura das caixas baixas → o caminho passava POR CIMA delas:
        ///     os guardas atravessavam-nas e o jogador ficava preso a tentar subir);
        ///  - raio maior do que a cápsula do jogador + skin width (antes 0,5 m < 0,53 m → prendia nos cantos).
        /// </summary>
        private void BakeNavMesh(GameObject level)
        {
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(level.transform, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
                new List<NavMeshBuildMarkup>(), sources);

            int notWalkable = NavMesh.GetAreaFromName("Not Walkable");
            if (notWalkable < 0) notWalkable = 1;
            for (int i = 0; i < sources.Count; i++)
            {
                var s = sources[i];
                if (s.component != null && s.component.gameObject.name != FloorName)
                {
                    s.area = notWalkable;
                    sources[i] = s;
                }
            }

            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = NavAgentRadius;
            settings.agentHeight = PlayerHeight;
            settings.agentClimb = NavStepHeight;

            var bounds = new Bounds(Vector3.zero, new Vector3(_cols * Cell + 8f, 10f, _rows * Cell + 8f));
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            level.AddComponent<RuntimeNavMesh>().Init(NavMesh.AddNavMeshData(data), data);
        }

        // ------------------------------------------------------------------ Jogador

        private PlayerController SpawnPlayer(Vector3 position)
        {
            var root = new GameObject("Player");
            root.SetActive(false); // configurar tudo antes do Awake
            root.transform.position = position;

            // Valores explícitos e coerentes com o NavMesh (ver BakeNavMesh)
            var cc = root.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, PlayerHeight * 0.5f, 0f);
            cc.height = PlayerHeight;
            cc.radius = PlayerRadius;
            cc.skinWidth = PlayerSkinWidth;
            cc.stepOffset = PlayerStepOffset;
            cc.slopeLimit = 40f;
            cc.minMoveDistance = 0f;

            var rig = BuildPlayerVisual(root.transform);
            // O CharacterController flutua "skinWidth" acima do chão: o corpo visível desce o mesmo (pés assentes no chão)
            rig.Model.localPosition += Vector3.down * PlayerSkinWidth;

            var health = root.AddComponent<Health>();
            health.maxHealth = 100f;

            root.AddComponent<PlayerAnimator>(); // só atua se houver modelo 3D animado
            var player = root.AddComponent<PlayerController>();
            player.model = rig.Model;
            player.swordPivot = rig.WeaponPivot;
            player.bodyRenderer = rig.Torso;

            // Pequena luz à volta do jogador (para ele se ver no escuro)
            AddPointLight(root.transform, new Vector3(0f, 3f, 0f), new Color(1f, 0.9f, 0.75f), 6.5f, 1.6f);

            root.SetActive(true);
            return player;
        }

        /// <summary>
        /// Corpo do jogador: o modelo 3D animado (Resources/VEIL_PlayerCharacter, gerado pelo importador
        /// a partir de Assets/VEIL/Character) ou, se ainda não existir, a personagem procedimental.
        /// </summary>
        private static CharacterFactory.Rig BuildPlayerVisual(Transform root)
        {
            var prefab = Resources.Load<GameObject>(PlayerCharacterResource);
            if (prefab == null || prefab.GetComponentInChildren<Animator>() == null) return CharacterFactory.BuildPlayer(root);

            var model = Instantiate(prefab, root, false);
            model.name = "Model";
            // Pés (vértice mais baixo) exatamente no chão, segundo a medição do importador
            var rigInfo = model.GetComponent<CharacterRigInfo>();
            model.transform.localPosition = Vector3.up * (rigInfo != null ? rigInfo.groundOffset : 0f);
            model.transform.localRotation = Quaternion.identity;
            var pivot = new GameObject("WeaponPivot").transform;
            pivot.SetParent(model.transform, false);
            pivot.localPosition = new Vector3(0f, 1.1f, 0f);
            CharacterFactory.BuildKnife(pivot, new Vector3(0.35f, 0f, 0.4f)); // passa para a mão no PlayerAnimator
            var body = model.GetComponentInChildren<SkinnedMeshRenderer>();
            return new CharacterFactory.Rig { Model = model.transform, Torso = body, WeaponPivot = pivot };
        }

        public const string PlayerCharacterResource = "VEIL_PlayerCharacter";

        private static Light AddPointLight(Transform parent, Vector3 localPos, Color color, float range, float intensity)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }

        // ------------------------------------------------------------------ Guardas

        private EnemyAI SpawnEnemy(PlayerController player, Vector3 spawn, GuardType type, Vector3[] route, LevelData data)
        {
            var profile = GuardTypeSettings.ProfileFor(type);

            var root = new GameObject("Guarda");
            root.SetActive(false);
            root.transform.position = spawn;
            // Começa virado para o próximo ponto do percurso (ou numa direção aleatória se for posto fixo)
            Vector3 look = route.Length > 1 ? route[1] - spawn : Quaternion.Euler(0f, Random.Range(0, 4) * 90f, 0f) * Vector3.forward;
            look.y = 0f;
            root.transform.rotation = Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look : Vector3.forward);

            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1f, 0f);
            col.height = 2f;
            col.radius = 0.45f;

            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.45f;
            agent.height = 2f;
            agent.angularSpeed = 540f;
            agent.acceleration = 30f;
            agent.stoppingDistance = 0.3f;

            var rig = CharacterFactory.BuildGuard(root.transform, type, profile);

            var health = root.AddComponent<Health>();
            health.maxHealth = profile.maxHealth;

            // Valores base do nível × atributos do tipo de guarda (o sistema de disparo fica intacto)
            var ai = root.AddComponent<EnemyAI>();
            ai.type = type;
            ai.profile = profile;
            ai.patrolPoints = route;
            ai.target = player;
            ai.bodyRenderer = rig.Torso;
            ai.aimLaser = rig.AimLaser;
            ai.viewDistance = data.GuardViewDistance * profile.viewDistanceMultiplier;
            ai.viewAngle = profile.viewAngle;
            ai.hearingRadius = profile.hearingRadius;
            ai.chaseSpeed = data.GuardChaseSpeed;
            ai.timeToConfirmTarget = data.GuardConfirmTime;
            // Dificuldade da operação: reação, cadáveres e coordenação por rádio
            ai.reactionScale = data.GuardReaction;
            ai.investigatesCorpses = data.CorpseInvestigation;
            ai.allyAlertRadius *= data.RadioRange;
            ai.corpseAlertRadius *= data.RadioRange;

            // Animações (Idle/Walk/Run/Turn) por Animator + Blend Tree, sincronizadas com o NavMeshAgent
            // (depois do EnemyAI e do Health: o guarda tem de ter um só "cérebro")
            GuardAnimator.Attach(root, rig.Model);

            // LANTERNA: luz spot verdadeira, na ponta da arma, com o mesmo ângulo e alcance da visão do guarda.
            // As caixas fazem sombra → o jogador pode esconder-se na sombra.
            var lampGo = new GameObject("Flashlight");
            lampGo.transform.SetParent(root.transform, false);
            lampGo.transform.localPosition = new Vector3(0.15f, 1.25f, 1.15f);
            lampGo.transform.localRotation = Quaternion.Euler(Mathf.Atan2(1.25f, ai.viewDistance * 0.75f) * Mathf.Rad2Deg, 0f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.spotAngle = ai.viewAngle + 6f;
            lamp.innerSpotAngle = ai.viewAngle * 0.7f;
            lamp.range = ai.viewDistance + 2.5f;
            lamp.intensity = 9f;
            lamp.color = new Color(1f, 0.93f, 0.7f);
            lamp.shadows = LightShadows.Soft;
            lamp.shadowStrength = 0.95f;
            ai.flashlight = lamp;

            // Laser a brilhar no escuro
            foreach (var r in rig.AimLaser.GetComponentsInChildren<Renderer>())
                r.material = Gfx.MakeGlow(new Color(1f, 0.15f, 0.1f, 0.95f));

            // Feixe da lanterna desenhado no chão (cortado pelas caixas)
            var cone = new GameObject("VisionCone");
            cone.AddComponent<MeshFilter>();
            var mr = cone.AddComponent<MeshRenderer>();
            mr.material = Gfx.MakeGlow(new Color(1f, 0.95f, 0.6f, 0.12f));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            cone.AddComponent<VisionConeVisual>().enemy = ai;

            root.SetActive(true);
            return ai;
        }

        /// <summary>
        /// Percurso de patrulha: o desenhado no nível (Routes) ou, se não existir,
        /// o ponto inicial + 3 pontos aleatórios alcançáveis perto dele.
        /// </summary>
        private Vector3[] MakePatrolRoute(LevelData data, int guardIndex, Vector3 spawn)
        {
            var cells = data.GetRoute(guardIndex);
            if (cells.Count > 0)
            {
                var route = new List<Vector3>();
                foreach (var cell in cells)
                {
                    Vector3 p = CellToWorld(cell.x, cell.y);
                    if (NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas)) route.Add(hit.position);
                }
                if (route.Count > 0) return route.ToArray();
            }

            var points = new List<Vector3> { spawn };
            int tries = 0;
            while (points.Count < 4 && tries++ < 40)
            {
                if (!EnemyAI.RandomPointNear(spawn, 7f, out var p)) continue;
                if (Vector3.Distance(p, points[points.Count - 1]) < 3f) continue;
                points.Add(p);
            }
            return points.ToArray();
        }

        // ------------------------------------------------------------------ Câmara e luz

        private static void SetupCameraAndLight(Transform player, Vector2 levelExtents)
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
            }
            cam.fieldOfView = 42f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.01f, 0.012f, 0.02f);
            var follow = cam.gameObject.GetComponent<CameraFollow>();
            if (follow == null) follow = cam.gameObject.AddComponent<CameraFollow>();
            follow.target = player;
            follow.offset = new Vector3(0f, 24f, -8f); // quase de cima, como nos jogos stealth top-down
            follow.levelExtents = levelExtents;        // varrimento de "câmara de vigilância" no menu

            // NOITE: só um luar azulado muito fraco — o resto da luz vem das lanternas dos guardas
            Light light = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { light = l; break; }
            if (light == null)
            {
                light = new GameObject("Directional Light").AddComponent<Light>();
                light.type = LightType.Directional;
            }
            light.color = new Color(0.45f, 0.55f, 0.85f);
            light.intensity = 0.22f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.6f;
            light.transform.rotation = Quaternion.Euler(62f, -35f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.055f, 0.062f, 0.09f);
            RenderSettings.fog = false;
        }
    }

    /// <summary>Guarda o NavMesh construído em runtime e remove-o quando o nível é descarregado.</summary>
    public class RuntimeNavMesh : MonoBehaviour
    {
        private NavMeshDataInstance _instance;
        private NavMeshData _data;

        public void Init(NavMeshDataInstance instance, NavMeshData data)
        {
            _instance = instance;
            _data = data;
        }

        private void OnDestroy()
        {
            if (_instance.valid) _instance.Remove();
            if (_data != null) Destroy(_data);
        }
    }
}
