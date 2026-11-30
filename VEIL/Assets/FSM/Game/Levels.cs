using System;
using System.Collections.Generic;
using AulaFSM.Enemy;
using AulaFSM.Mission;
using UnityEngine;

namespace AulaFSM
{
    /// <summary>
    /// Definição de um nível (uma operação da campanha): mapa, salas, guardas, missão e dificuldade.
    /// Os 10 níveis predefinidos estão em Game/CampaignLibrary.cs e são guardados como ScriptableObjects
    /// (Assets/FSM/Resources/Levels/*.asset) editáveis no Inspector.
    ///
    /// O mapa é desenhado em texto (cada carácter = 2x2 metros):
    ///   Estrutura:  .  chão   W  parede   Y  pilar
    ///   Cobertura:  #  caixa alta   B  caixas empilhadas   o  caixas baixas (não tapam a visão)
    ///               U  prateleiras   N  contentor   V  veículo
    ///   Mobiliário: R  bastidor de servidores   A  armário/arquivo   Q  quadro elétrico
    ///               J  secretária (baixa)   M  consola de vigilância (baixa)   L  bancada de laboratório (baixa)
    ///   Jogo:       P  jogador   G  diamante   E H S F  guardas (normal, pesado, atirador, rápido)
    ///   Missão:     T terminal   C câmara   D porta de segurança   K cartão   X equipamento   I informação   Z saída
    ///
    /// Rooms: salas como "zona x0,y0 x1,y1 NOME" (pavimento, iluminação e nome mostrado no HUD).
    ///   Zonas: w armazém · d cais · y pátio/garagem · p produção · s servidores · c segurança · o escritório
    ///          a arquivo · v cofre/núcleo · e elétrica · l laboratório · m comunicações · b caserna
    ///          r receção · h corredor · x saída/evacuação
    /// Routes: um percurso por guarda, pela ordem em que aparecem no mapa (linha a linha).
    ///   Formato "coluna,linha coluna,linha ..." — um só ponto = guarda de posto fixo (roda devagar).
    /// </summary>
    [Serializable]
    public class LevelData
    {
        [Header("Identidade")]
        public string Name = "Nível";
        public string Location = "";
        [TextArea] public string Hint = "";
        [Tooltip("Zona por omissão (ver legenda) e nome da área geral.")]
        public string DefaultZone = "w";
        public string DefaultZoneName = "ARMAZÉM";

        [Header("Mapa")]
        public string[] Map = Array.Empty<string>();
        public string[] Rooms = Array.Empty<string>();
        public string[] Routes = Array.Empty<string>();

        [Header("Dificuldade")]
        public float GuardViewDistance = 9f;
        public float GuardChaseSpeed = 4.4f;
        public float GuardConfirmTime = 0.2f;
        [Tooltip("Multiplica a rapidez de reação dos guardas.")]
        public float GuardReaction = 1f;
        [Tooltip("Os guardas reparam em cadáveres e dão o alerta (a partir do nível intermédio).")]
        public bool CorpseInvestigation = true;
        [Tooltip("Alcance dos avisos por rádio (coordenação entre guardas).")]
        public float RadioRange = 1f;
        public float CameraRange = 9f;
        [Tooltip("Segundos que uma câmara precisa de te ver para dar o alarme.")]
        public float CameraDetectTime = 0.9f;

        [Header("Missão")]
        public MissionDef Mission = new MissionDef();

        public static bool TryGetGuardType(char c, out GuardType type)
        {
            switch (c)
            {
                case 'E': type = GuardType.Normal; return true;
                case 'H': type = GuardType.Pesado; return true;
                case 'S': type = GuardType.Atirador; return true;
                case 'F': type = GuardType.Rapido; return true;
                default: type = GuardType.Normal; return false;
            }
        }

        public int Cols { get { int n = 0; foreach (var r in Map) n = Mathf.Max(n, r.Length); return n; } }
        public int RowsCount => Map.Length;

        public int GuardCount => Count(c => TryGetGuardType(c, out _));
        public int CameraCount => Count(c => c == 'C');

        public int Count(Func<char, bool> pred)
        {
            int n = 0;
            foreach (var row in Map) foreach (char c in row) if (pred(c)) n++;
            return n;
        }

        /// <summary>Converte o texto de um percurso em células (coluna, linha).</summary>
        public List<Vector2Int> GetRoute(int guardIndex)
        {
            var result = new List<Vector2Int>();
            if (Routes == null || guardIndex >= Routes.Length || string.IsNullOrWhiteSpace(Routes[guardIndex])) return result;
            foreach (var token in Routes[guardIndex].Split(' '))
            {
                var parts = token.Split(',');
                if (parts.Length == 2 && int.TryParse(parts[0], out int c) && int.TryParse(parts[1], out int r))
                    result.Add(new Vector2Int(c, r));
            }
            return result;
        }

        /// <summary>Sala lida de Rooms ("zona x0,y0 x1,y1 NOME").</summary>
        public struct Room
        {
            public char Zone;
            public RectInt Cells;   // inclusivo nas duas pontas
            public string Name;
        }

        public List<Room> ParseRooms()
        {
            var list = new List<Room>();
            if (Rooms == null) return list;
            foreach (var line in Rooms)
            {
                var parts = line.Split(new[] { ' ' }, 4, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4) continue;
                var a = parts[1].Split(',');
                var b = parts[2].Split(',');
                if (a.Length != 2 || b.Length != 2) continue;
                int x0 = int.Parse(a[0]), y0 = int.Parse(a[1]), x1 = int.Parse(b[0]), y1 = int.Parse(b[1]);
                list.Add(new Room { Zone = parts[0][0], Cells = new RectInt(x0, y0, x1 - x0, y1 - y0), Name = parts[3] });
            }
            return list;
        }

        /// <summary>Nível de dificuldade da campanha (1 introdução … 5 especialista).</summary>
        public static string TierName(int index)
        {
            switch (index / 2)
            {
                case 0: return "INTRODUÇÃO";
                case 1: return "APRENDIZAGEM";
                case 2: return "INTERMÉDIO";
                case 3: return "AVANÇADO";
                default: return "ESPECIALISTA";
            }
        }

        /// <summary>Todos os níveis da campanha (assets se existirem e estiverem atualizados, senão os predefinidos).</summary>
        public static LevelData[] All => Campaign.Levels;
    }

    /// <summary>Nível atual + progresso guardado (PlayerPrefs): desbloqueios, diamantes e estrelas.</summary>
    public static class LevelManager
    {
        private const string UnlockedKey = "fsm_unlocked";
        private const string GemsKey = "fsm_gems";
        private const string DoneKey = "fsm_done_";
        private const string StarsKey = "fsm_stars_";
        private const string RankKey = "fsm_rank_";
        private const string TimeKey = "fsm_time_";

        /// <summary>A última conclusão bateu o recorde de tempo / de nota deste nível? (ecrã de vitória)</summary>
        public static bool LastWasBestTime { get; private set; }
        public static bool LastWasBestRank { get; private set; }

        public static int CurrentLevel = -1;
        public static bool SkipMenu;

        public static int Count => LevelData.All.Length;
        public static int Unlocked => Mathf.Clamp(PlayerPrefs.GetInt(UnlockedKey, 1), 1, Count);
        public static int TotalGems => PlayerPrefs.GetInt(GemsKey, 0);
        public static bool IsCompleted(int i) => PlayerPrefs.GetInt(DoneKey + i, 0) == 1;
        public static int BestStars(int i) => PlayerPrefs.GetInt(StarsKey + i, 0);
        /// <summary>Melhor nota (S, A, B, C) ou "" se ainda não foi concluído.</summary>
        public static string BestRank(int i) => PlayerPrefs.GetString(RankKey + i, "");
        /// <summary>Melhor tempo em segundos (0 = sem registo).</summary>
        public static float BestTime(int i) => PlayerPrefs.GetFloat(TimeKey + i, 0f);

        private static int RankValue(string rank) => rank == "S" ? 4 : rank == "A" ? 3 : rank == "B" ? 2 : rank == "C" ? 1 : 0;
        public static bool IsUnlocked(int i) => i < Unlocked;
        public static bool HasNext => CurrentLevel + 1 < Count;

        public static LevelData Current
        {
            get
            {
                EnsureInit();
                return LevelData.All[CurrentLevel];
            }
        }

        public static void EnsureInit()
        {
            if (CurrentLevel < 0 || CurrentLevel >= Count)
                CurrentLevel = Mathf.Clamp(Unlocked - 1, 0, Count - 1);
        }

        /// <summary>Guarda o melhor desempenho do nível e desbloqueia o seguinte.</summary>
        public static void CompleteLevel(int index, int gemsCollected, int stars, string rank, float time)
        {
            float bestTime = BestTime(index);
            LastWasBestTime = bestTime <= 0f || time < bestTime;
            LastWasBestRank = IsCompleted(index) && RankValue(rank) > RankValue(BestRank(index));
            if (LastWasBestTime) PlayerPrefs.SetFloat(TimeKey + index, time);
            if (RankValue(rank) > RankValue(BestRank(index))) PlayerPrefs.SetString(RankKey + index, rank);
            PlayerPrefs.SetInt(DoneKey + index, 1);
            PlayerPrefs.SetInt(UnlockedKey, Mathf.Max(Unlocked, Mathf.Min(Count, index + 2)));
            PlayerPrefs.SetInt(GemsKey, TotalGems + gemsCollected);
            PlayerPrefs.SetInt(StarsKey + index, Mathf.Max(BestStars(index), stars));
            PlayerPrefs.Save();
        }

        public static void ResetProgress()
        {
            PlayerPrefs.DeleteKey(UnlockedKey);
            PlayerPrefs.DeleteKey(GemsKey);
            for (int i = 0; i < Count; i++)
            {
                PlayerPrefs.DeleteKey(DoneKey + i);
                PlayerPrefs.DeleteKey(StarsKey + i);
                PlayerPrefs.DeleteKey(RankKey + i);
                PlayerPrefs.DeleteKey(TimeKey + i);
            }
            PlayerPrefs.Save();
            CurrentLevel = 0;
        }
    }
}
