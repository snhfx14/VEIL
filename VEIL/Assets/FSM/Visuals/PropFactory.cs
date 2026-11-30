using System.Collections.Generic;
using UnityEngine;

namespace AulaFSM.Visuals
{
    /// <summary>
    /// Adereços reutilizáveis dos cenários (o equivalente a prefabs, gerados por código como o resto do jogo).
    /// Cada adereço ocupa UMA célula do mapa (2x2 m) e tem um colisor com o tamanho real:
    ///  - ALTOS (≥ 1,8 m) tapam a visão dos guardas: parede, pilar, prateleiras, contentor, veículo,
    ///    bastidor de servidores, armário de arquivo, quadro elétrico;
    ///  - BAIXOS (≤ 0,85 m de colisor) bloqueiam a passagem mas não a visão: secretária, consola, bancada.
    /// Os colisores entram no NavMesh como obstáculos (o caminho contorna-os).
    /// </summary>
    public static class PropFactory
    {
        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        /// <summary>Material partilhado (menos materiais = melhor desempenho).</summary>
        public static Material Mat(Color c, Texture tex = null, Vector2? tiling = null, float smooth = 0.12f)
        {
            string key = $"{c}{(tex != null ? tex.name : "")}{tiling}{smooth}";
            if (Mats.TryGetValue(key, out var m) && m != null) return m;
            m = Gfx.Make(c, tex, tiling, smooth);
            Mats[key] = m;
            return m;
        }

        private static readonly Dictionary<Color, Material> Glows = new Dictionary<Color, Material>();
        public static Material Glow(Color c)
        {
            if (Glows.TryGetValue(c, out var m) && m != null) return m;
            m = Gfx.MakeGlow(c);
            Glows[c] = m;
            return m;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCaches() { Mats.Clear(); Glows.Clear(); }

        // ------------------------------------------------------------------ Peças
        private static GameObject Root(Transform parent, string name, Vector3 cell, Vector3 colliderSize, float yaw = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = cell;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, colliderSize.y * 0.5f, 0f);
            col.size = colliderSize;
            go.isStatic = true;
            return go;
        }

        /// <summary>Peça visual com material partilhado (sem colisor). outline = contorno estilizado.</summary>
        private static GameObject Piece(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool outline = false, Vector3? euler = null)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            if (outline) Gfx.AddOutline(go, type, 0.03f);
            return go;
        }

        private static void Shadowless(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ Estrutura
        /// <summary>Parede interior (bloco de 2 m com rodapé e remate). A cor do painel varia com a zona.</summary>
        public static GameObject Wall(Transform parent, Vector3 cell, char zone)
        {
            const float h = 2.6f;
            var go = Root(parent, "Wall", cell, new Vector3(2f, h, 2f));
            Color tint = zone == 'l' ? new Color(0.85f, 0.88f, 0.9f) : zone == 'o' || zone == 'r' ? new Color(0.78f, 0.74f, 0.68f)
                       : zone == 's' || zone == 'v' ? new Color(0.5f, 0.55f, 0.62f) : zone == 'b' || zone == 'y' ? new Color(0.62f, 0.64f, 0.56f) : new Color(0.66f, 0.68f, 0.72f);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, h * 0.5f, 0f), new Vector3(2f, h, 2f), Mat(tint, ProceduralTextures.Panel, new Vector2(1f, 1f)));
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, h + 0.03f, 0f), new Vector3(2.02f, 0.06f, 2.02f), Mat(new Color(0.16f, 0.17f, 0.19f)));
            return go;
        }

        /// <summary>Pilar de betão (mais estreito do que a célula: passa-se à volta).</summary>
        public static GameObject Pillar(Transform parent, Vector3 cell)
        {
            var go = Root(parent, "Pillar", cell, new Vector3(0.9f, 3f, 0.9f));
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1.5f, 0f), new Vector3(0.9f, 3f, 0.9f), Mat(new Color(0.7f, 0.7f, 0.7f), ProceduralTextures.Concrete), true);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.6f, 0f), new Vector3(0.94f, 0.25f, 0.94f), Mat(new Color(0.9f, 0.7f, 0.15f)));
            return go;
        }

        // ------------------------------------------------------------------ Armazém / cais
        /// <summary>Prateleiras metálicas com paletes e caixas (cobertura alta).</summary>
        public static GameObject Shelving(Transform parent, Vector3 cell, System.Random rng)
        {
            var go = Root(parent, "Shelving", cell, new Vector3(1.9f, 2.4f, 1.3f));
            var frame = Mat(new Color(0.2f, 0.33f, 0.55f));
            var beam = Mat(new Color(0.9f, 0.5f, 0.12f));
            foreach (float x in new[] { -0.92f, 0.92f })
                foreach (float z in new[] { -0.6f, 0.6f })
                    Piece(PrimitiveType.Cube, go.transform, new Vector3(x, 1.2f, z), new Vector3(0.07f, 2.4f, 0.07f), frame);
            for (int level = 0; level < 3; level++)
            {
                float y = 0.15f + level * 0.8f;
                Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, y, 0f), new Vector3(1.9f, 0.06f, 1.25f), beam);
                int boxes = rng.Next(1, 4);
                for (int b = 0; b < boxes; b++)
                {
                    float bx = -0.6f + b * 0.6f + (float)rng.NextDouble() * 0.1f;
                    float s = 0.4f + (float)rng.NextDouble() * 0.2f;
                    var tex = rng.Next(2) == 0 ? ProceduralTextures.Crate : ProceduralTextures.CrateDark;
                    Piece(PrimitiveType.Cube, go.transform, new Vector3(bx, y + 0.03f + s * 0.5f, 0f), new Vector3(s * 1.1f, s, s), Mat(Color.white, tex), false, new Vector3(0f, rng.Next(-10, 10), 0f));
                }
            }
            return go;
        }

        /// <summary>Contentor marítimo (chapa ondulada colorida).</summary>
        public static GameObject Container(Transform parent, Vector3 cell, int colorIndex)
        {
            Color[] colors = { new Color(0.62f, 0.2f, 0.16f), new Color(0.18f, 0.36f, 0.52f), new Color(0.24f, 0.45f, 0.3f), new Color(0.7f, 0.5f, 0.18f) };
            var go = Root(parent, "Container", cell, new Vector3(2f, 2.5f, 2f));
            var c = colors[Mathf.Abs(colorIndex) % colors.Length];
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1.25f, 0f), new Vector3(2f, 2.5f, 2f), Mat(c, ProceduralTextures.Container, new Vector2(1f, 1f), 0.3f), true);
            return go;
        }

        /// <summary>Veículo: carro (garagens) ou empilhador (armazém/produção/cais).</summary>
        public static GameObject Vehicle(Transform parent, Vector3 cell, char zone, System.Random rng)
        {
            bool car = zone == 'y' || zone == 'r';
            float yaw = rng.Next(2) == 0 ? 0f : 180f;
            var go = Root(parent, car ? "Car" : "Forklift", cell, new Vector3(car ? 1.8f : 1.3f, 1.6f, car ? 1.9f : 1.9f), car ? 90f + yaw : yaw);
            var dark = Mat(new Color(0.1f, 0.1f, 0.12f));
            if (car)
            {
                Color[] paints = { new Color(0.12f, 0.13f, 0.16f), new Color(0.55f, 0.57f, 0.6f), new Color(0.35f, 0.08f, 0.08f), new Color(0.85f, 0.86f, 0.88f) };
                var paint = Mat(paints[rng.Next(paints.Length)], null, null, 0.7f);
                Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.5f, 0f), new Vector3(1.75f, 0.6f, 1.9f), paint, true);
                Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1f, -0.1f), new Vector3(1.5f, 0.45f, 1.1f), Mat(new Color(0.15f, 0.2f, 0.26f), null, null, 0.9f));
                foreach (float x in new[] { -0.75f, 0.75f })
                    foreach (float z in new[] { -0.6f, 0.6f })
                        Piece(PrimitiveType.Cylinder, go.transform, new Vector3(x, 0.3f, z), new Vector3(0.55f, 0.12f, 0.55f), dark, false, new Vector3(0f, 0f, 90f));
                var lights = Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.6f, 0.96f), new Vector3(1.5f, 0.08f, 0.02f), Glow(new Color(1f, 0.95f, 0.8f, 0.9f)));
                lights.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            else
            {
                var yellow = Mat(new Color(0.92f, 0.68f, 0.12f), null, null, 0.4f);
                Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.55f, -0.2f), new Vector3(1.1f, 0.8f, 1.2f), yellow, true);
                Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1.35f, -0.25f), new Vector3(1f, 0.06f, 1f), dark);
                foreach (float x in new[] { -0.45f, 0.45f })
                    Piece(PrimitiveType.Cube, go.transform, new Vector3(x, 0.95f, -0.25f), new Vector3(0.06f, 0.8f, 0.06f), dark);
                Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1f, 0.45f), new Vector3(0.9f, 1.6f, 0.1f), dark);
                // Garfos e palete com a caixa DENTRO do colisor (entre o mastro, z 0,5, e o limite do colisor, z 0,95).
                // Antes iam até z 1,2–1,25 e a caixa ficava 0,25 m fora do colisor → as balas e o jogador atravessavam-na.
                // Encolher o visual (em vez de alargar o colisor) mantém o NavMesh e as rotas exatamente iguais.
                foreach (float x in new[] { -0.3f, 0.3f })
                    Piece(PrimitiveType.Cube, go.transform, new Vector3(x, 0.1f, 0.72f), new Vector3(0.1f, 0.05f, 0.45f), dark);
                var pallet = Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.35f, 0.72f), new Vector3(0.8f, 0.5f, 0.44f), Mat(Color.white, ProceduralTextures.Crate), false);
            }
            return go;
        }

        // ------------------------------------------------------------------ Tecnologia
        /// <summary>Bastidor de servidores (preto, com LEDs a brilhar e grelha de ventilação).</summary>
        public static GameObject ServerRack(Transform parent, Vector3 cell, System.Random rng)
        {
            var go = Root(parent, "ServerRack", cell, new Vector3(1.7f, 2.2f, 1.3f));
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1.1f, 0f), new Vector3(1.7f, 2.2f, 1.3f), Mat(new Color(0.08f, 0.09f, 0.1f), null, null, 0.5f), true);
            var unit = Mat(new Color(0.16f, 0.17f, 0.19f));
            Color[] ledColors = { new Color(0.3f, 0.85f, 1f), new Color(0.35f, 1f, 0.5f), new Color(1f, 0.6f, 0.2f) };
            foreach (float z in new[] { 0.66f, -0.66f })
                for (int i = 0; i < 7; i++)
                {
                    float y = 0.3f + i * 0.27f;
                    Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, y, z), new Vector3(1.5f, 0.2f, 0.02f), unit);
                    var led = Piece(PrimitiveType.Cube, go.transform, new Vector3(-0.55f + (float)rng.NextDouble() * 0.3f, y, z * 1.02f), new Vector3(0.25f, 0.03f, 0.01f),
                        Glow(ledColors[rng.Next(ledColors.Length)]));
                    led.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            return go;
        }

        /// <summary>Consola de vigilância: bancada baixa com monitores acesos (imagens de câmaras).</summary>
        public static GameObject Console(Transform parent, Vector3 cell, System.Random rng)
        {
            var go = Root(parent, "Console", cell, new Vector3(1.8f, 0.85f, 1f));
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.42f, 0f), new Vector3(1.8f, 0.85f, 0.95f), Mat(new Color(0.14f, 0.15f, 0.17f)), true);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.87f, -0.1f), new Vector3(1.7f, 0.04f, 0.7f), Mat(new Color(0.22f, 0.23f, 0.26f)));
            for (int i = 0; i < 3; i++)
            {
                float x = -0.6f + i * 0.6f;
                Piece(PrimitiveType.Cube, go.transform, new Vector3(x, 1.2f, 0.3f), new Vector3(0.56f, 0.38f, 0.04f), Mat(new Color(0.06f, 0.06f, 0.07f)), false, new Vector3(-12f, 0f, 0f));
                Color screen = rng.Next(3) == 0 ? new Color(0.3f, 0.75f, 0.45f) : new Color(0.35f, 0.6f, 0.85f);
                var s = Piece(PrimitiveType.Cube, go.transform, new Vector3(x, 1.2f, 0.275f), new Vector3(0.5f, 0.32f, 0.01f), Glow(screen), false, new Vector3(-12f, 0f, 0f));
                s.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.9f, -0.25f), new Vector3(0.5f, 0.02f, 0.18f), Mat(new Color(0.1f, 0.1f, 0.12f)));
            return go;
        }

        /// <summary>Quadro elétrico / transformador (cinzento, faixas de aviso, mostradores).</summary>
        public static GameObject ElectricalCabinet(Transform parent, Vector3 cell, System.Random rng)
        {
            var go = Root(parent, "ElectricalCabinet", cell, new Vector3(1.8f, 2.1f, 1.1f));
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1.05f, 0f), new Vector3(1.8f, 2.1f, 1.1f), Mat(new Color(0.46f, 0.5f, 0.48f), null, null, 0.3f), true);
            var warn = Mat(new Color(0.95f, 0.72f, 0.15f));
            foreach (float z in new[] { 0.56f, -0.56f })
            {
                Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1.6f, z), new Vector3(1.4f, 0.12f, 0.02f), warn);
                Piece(PrimitiveType.Cube, go.transform, new Vector3(-0.4f, 1f, z), new Vector3(0.7f, 1f, 0.02f), Mat(new Color(0.36f, 0.4f, 0.38f)));
                Piece(PrimitiveType.Cube, go.transform, new Vector3(0.4f, 1f, z), new Vector3(0.7f, 1f, 0.02f), Mat(new Color(0.36f, 0.4f, 0.38f)));
                var led = Piece(PrimitiveType.Cube, go.transform, new Vector3(0.6f, 1.75f, z * 1.02f), new Vector3(0.08f, 0.05f, 0.01f), Glow(rng.Next(2) == 0 ? new Color(0.4f, 1f, 0.5f) : new Color(1f, 0.3f, 0.2f)));
                led.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Piece(PrimitiveType.Cylinder, go.transform, new Vector3(0f, 2.15f, 0f), new Vector3(0.15f, 0.1f, 0.15f), Mat(new Color(0.1f, 0.1f, 0.1f)));
            return go;
        }

        /// <summary>Bancada de laboratório (branca, com equipamento e frascos a brilhar).</summary>
        public static GameObject LabBench(Transform parent, Vector3 cell, System.Random rng)
        {
            var go = Root(parent, "LabBench", cell, new Vector3(1.8f, 0.85f, 1f));
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.42f, 0f), new Vector3(1.8f, 0.85f, 0.95f), Mat(new Color(0.85f, 0.88f, 0.9f), null, null, 0.4f), true);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.87f, 0f), new Vector3(1.85f, 0.04f, 1f), Mat(new Color(0.2f, 0.22f, 0.25f), null, null, 0.7f));
            Color[] liquids = { new Color(0.35f, 1f, 0.6f, 0.9f), new Color(0.4f, 0.8f, 1f, 0.9f), new Color(1f, 0.5f, 0.8f, 0.9f) };
            for (int i = 0; i < 4; i++)
            {
                var flask = Piece(PrimitiveType.Cylinder, go.transform, new Vector3(-0.7f + i * 0.25f, 1f, 0.15f - (i % 2) * 0.2f), new Vector3(0.1f, 0.12f, 0.1f), Glow(liquids[rng.Next(liquids.Length)]));
                flask.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0.45f, 1.05f, 0f), new Vector3(0.45f, 0.3f, 0.4f), Mat(new Color(0.75f, 0.78f, 0.8f)));
            Piece(PrimitiveType.Cylinder, go.transform, new Vector3(0.45f, 1.28f, 0.05f), new Vector3(0.08f, 0.12f, 0.08f), Mat(new Color(0.2f, 0.2f, 0.22f)));
            return go;
        }

        // ------------------------------------------------------------------ Escritórios / arquivos
        /// <summary>Secretária com monitor, papéis e cadeira (cobertura baixa).</summary>
        public static GameObject Desk(Transform parent, Vector3 cell, char zone, System.Random rng)
        {
            float yaw = rng.Next(4) * 90f;
            var go = Root(parent, "Desk", cell, new Vector3(1.6f, 0.8f, 0.9f), yaw);
            var top = Mat(zone == 'o' || zone == 'r' ? new Color(1f, 1f, 1f) : new Color(0.65f, 0.67f, 0.7f), zone == 'o' || zone == 'r' ? ProceduralTextures.Wood : null);
            var leg = Mat(new Color(0.15f, 0.15f, 0.17f));
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.75f, 0f), new Vector3(1.6f, 0.06f, 0.85f), top, true);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(-0.72f, 0.37f, 0f), new Vector3(0.06f, 0.72f, 0.8f), leg);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0.72f, 0.37f, 0f), new Vector3(0.06f, 0.72f, 0.8f), leg);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0.2f, 1.05f, 0.25f), new Vector3(0.6f, 0.36f, 0.04f), Mat(new Color(0.06f, 0.06f, 0.07f)));
            var screen = Piece(PrimitiveType.Cube, go.transform, new Vector3(0.2f, 1.05f, 0.226f), new Vector3(0.54f, 0.3f, 0.01f), Glow(new Color(0.55f, 0.75f, 0.95f)));
            screen.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Piece(PrimitiveType.Cube, go.transform, new Vector3(-0.45f, 0.79f, -0.05f), new Vector3(0.3f, 0.02f, 0.22f), Mat(new Color(0.92f, 0.92f, 0.88f)), false, new Vector3(0f, rng.Next(-20, 20), 0f));
            // cadeira
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0.1f, 0.45f, -0.75f), new Vector3(0.5f, 0.08f, 0.5f), leg);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0.1f, 0.75f, -0.98f), new Vector3(0.5f, 0.55f, 0.06f), leg);
            return go;
        }

        /// <summary>Armários de arquivo / cacifos (cobertura alta).</summary>
        public static GameObject Archive(Transform parent, Vector3 cell, char zone)
        {
            var go = Root(parent, "Archive", cell, new Vector3(1.9f, 2f, 1f));
            bool lockers = zone == 'o' || zone == 'b';
            Color body = lockers ? new Color(0.32f, 0.42f, 0.5f) : new Color(0.45f, 0.47f, 0.42f);
            Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, 1f, 0f), new Vector3(1.9f, 2f, 1f), Mat(body, null, null, 0.35f), true);
            var line = Mat(body * 0.6f);
            int cols = lockers ? 4 : 2, rows = lockers ? 1 : 4;
            foreach (float z in new[] { 0.51f, -0.51f })
            {
                for (int c = 1; c < cols; c++) Piece(PrimitiveType.Cube, go.transform, new Vector3(-0.95f + c * 1.9f / cols, 1f, z), new Vector3(0.02f, 1.95f, 0.01f), line);
                for (int r = 1; r < rows; r++) Piece(PrimitiveType.Cube, go.transform, new Vector3(0f, r * 2f / rows, z), new Vector3(1.88f, 0.02f, 0.01f), line);
                for (int c = 0; c < cols; c++)
                    for (int r = 0; r < rows; r++)
                        Piece(PrimitiveType.Cube, go.transform, new Vector3(-0.95f + (c + 0.5f) * 1.9f / cols, (r + 0.75f) * 2f / rows, z * 1.01f), new Vector3(0.18f, 0.03f, 0.02f), Mat(new Color(0.75f, 0.76f, 0.78f), null, null, 0.8f));
            }
            return go;
        }
    }
}
