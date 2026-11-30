using System.Collections.Generic;
using UnityEngine;

namespace AulaFSM
{
    /// <summary>
    /// Disposição do nível em jogo (preenchida pelo DemoBootstrap): grelha, salas e a sala de cada ponto.
    /// Usado pelo HUD (nome da sala atual), pelos objetivos "entrar na zona" e pela iluminação.
    /// </summary>
    public static class LevelLayout
    {
        public const float Cell = 2f;

        public struct RoomInfo
        {
            public char Zone;
            public string Name;
            public RectInt Cells;     // inclusivo (x0..xMax, y0..yMax)
            public Vector3 Center;
            public Vector2 Size;      // metros
        }

        public static int Cols { get; private set; }
        public static int Rows { get; private set; }
        public static char DefaultZone { get; private set; } = 'w';
        public static string DefaultName { get; private set; } = "";
        public static readonly List<RoomInfo> Rooms = new List<RoomInfo>();

        public static void Init(int cols, int rows, char defaultZone, string defaultName, List<LevelData.Room> rooms)
        {
            Cols = cols;
            Rows = rows;
            DefaultZone = defaultZone;
            DefaultName = defaultName;
            Rooms.Clear();
            foreach (var r in rooms)
            {
                Vector3 a = CellToWorld(r.Cells.xMin, r.Cells.yMin), b = CellToWorld(r.Cells.xMax, r.Cells.yMax);
                Rooms.Add(new RoomInfo
                {
                    Zone = r.Zone, Name = r.Name, Cells = r.Cells,
                    Center = (a + b) * 0.5f,
                    Size = new Vector2(Mathf.Abs(b.x - a.x) + Cell, Mathf.Abs(b.z - a.z) + Cell)
                });
            }
        }

        public static Vector3 CellToWorld(int col, int row) =>
            new Vector3((col - (Cols - 1) * 0.5f) * Cell, 0f, ((Rows - 1) * 0.5f - row) * Cell);

        public static Vector2Int WorldToCell(Vector3 p) =>
            new Vector2Int(Mathf.RoundToInt(p.x / Cell + (Cols - 1) * 0.5f), Mathf.RoundToInt((Rows - 1) * 0.5f - p.z / Cell));

        /// <summary>Sala que contém o ponto (a última definida ganha); fora de salas = zona por omissão.</summary>
        public static RoomInfo RoomAt(Vector3 world)
        {
            var c = WorldToCell(world);
            for (int i = Rooms.Count - 1; i >= 0; i--)
            {
                var r = Rooms[i];
                if (c.x >= r.Cells.xMin && c.x <= r.Cells.xMax && c.y >= r.Cells.yMin && c.y <= r.Cells.yMax) return r;
            }
            return new RoomInfo { Zone = DefaultZone, Name = DefaultName };
        }

        /// <summary>Nome legível de cada tipo de zona.</summary>
        public static string ZoneKind(char z)
        {
            switch (z)
            {
                case 'w': return "Armazém";
                case 'd': return "Cais";
                case 'y': return "Exterior";
                case 'p': return "Produção";
                case 's': return "Servidores";
                case 'c': return "Segurança";
                case 'o': return "Escritório";
                case 'a': return "Arquivo";
                case 'v': return "Cofre";
                case 'e': return "Elétrica";
                case 'l': return "Laboratório";
                case 'm': return "Comunicações";
                case 'b': return "Caserna";
                case 'r': return "Receção";
                case 'x': return "Saída";
                default: return "Corredor";
            }
        }
    }
}
