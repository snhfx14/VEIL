using System.Collections.Generic;
using UnityEngine;

namespace AulaFSM.Enemy
{
    /// <summary>
    /// Coordenação entre guardas ("rádio" partilhado do nível):
    ///  - nível de alerta da ZONA (sobe com cada cadáver descoberto),
    ///  - registo de cadáveres já descobertos (para não repetir reações),
    ///  - pontos de procura reservados (cada guarda procura num sítio diferente),
    ///  - avisos por rádio aos colegas próximos.
    /// É reiniciado sempre que um nível é carregado.
    /// </summary>
    public static class GuardSquad
    {
        public const int MaxZoneAlert = 3;

        /// <summary>0 = calmo … 3 = zona em alerta máximo.</summary>
        public static int ZoneAlert { get; private set; }

        private static readonly HashSet<EnemyAI> DiscoveredCorpses = new HashSet<EnemyAI>();
        private static readonly Dictionary<EnemyAI, Vector3> SearchClaims = new Dictionary<EnemyAI, Vector3>();

        /// <summary>Comunicações cortadas (sabotagem): os avisos por rádio deixam de chegar aos colegas.</summary>
        public static bool RadioJammed;
        /// <summary>Multiplicador da distância de visão dos guardas (corte de energia = só lanternas).</summary>
        public static float VisionMultiplier = 1f;

        public static void Reset()
        {
            ZoneAlert = 0;
            DiscoveredCorpses.Clear();
            SearchClaims.Clear();
            RadioJammed = false;
            VisionMultiplier = 1f;
        }

        /// <summary>
        /// Alarme do sistema de segurança (câmaras): sobe o alerta da zona e manda os guardas num raio
        /// procurar na posição indicada. Com as comunicações cortadas o alarme não chega aos guardas.
        /// </summary>
        public static int RaiseAlarm(Vector3 position, float radius)
        {
            ZoneAlert = Mathf.Min(MaxZoneAlert, ZoneAlert + 1);
            if (RadioJammed) return 0;
            int count = 0;
            foreach (var g in EnemyAI.All)
            {
                if (g == null || g.Health.IsDead) continue;
                if (Vector3.Distance(g.transform.position, position) > radius) continue;
                if (g.ReceiveAlert(position)) count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ Cadáveres

        public static bool IsDiscovered(EnemyAI corpse) => DiscoveredCorpses.Contains(corpse);

        /// <summary>Regista um cadáver novo. Devolve true se ainda ninguém o tinha descoberto.</summary>
        public static bool RegisterCorpse(EnemyAI corpse)
        {
            if (corpse == null || !DiscoveredCorpses.Add(corpse)) return false;
            ZoneAlert = Mathf.Min(MaxZoneAlert, ZoneAlert + 1);
            return true;
        }

        // ------------------------------------------------------------------ Rádio

        /// <summary>
        /// Avisa os guardas num raio: passam a procurar perto de "position".
        /// Os que já estão em combate ignoram; cada guarda tem um tempo mínimo entre avisos.
        /// </summary>
        public static int Broadcast(EnemyAI sender, Vector3 position, float radius)
        {
            if (RadioJammed) return 0; // sem rádio, ninguém recebe o aviso
            int count = 0;
            foreach (var ally in EnemyAI.All)
            {
                if (ally == null || ally == sender || ally.Health.IsDead) continue;
                if (Vector3.Distance(ally.transform.position, sender.transform.position) > radius) continue;
                if (ally.ReceiveAlert(position)) count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ Procura coordenada

        /// <summary>
        /// Escolhe um ponto de procura perto de "center" que fique longe dos pontos já
        /// reservados pelos outros guardas (assim espalham-se em vez de irem todos ao mesmo sítio).
        /// </summary>
        public static Vector3 ClaimSearchPoint(EnemyAI guard, Vector3 center, float radius, float minSeparation)
        {
            Vector3 best = center;
            float bestScore = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                if (!EnemyAI.RandomPointNear(center, radius, out var p)) continue;
                float nearest = float.MaxValue;
                foreach (var kv in SearchClaims)
                    if (kv.Key != guard && kv.Key != null) nearest = Mathf.Min(nearest, Vector3.Distance(kv.Value, p));
                // preferir pontos afastados dos colegas e não demasiado perto do próprio guarda
                float score = Mathf.Min(nearest, minSeparation * 2f) + Random.value;
                if (score > bestScore) { bestScore = score; best = p; }
            }
            SearchClaims[guard] = best;
            return best;
        }

        public static void ReleaseSearchPoint(EnemyAI guard) => SearchClaims.Remove(guard);
    }
}
