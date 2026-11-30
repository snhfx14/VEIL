using System;
using System.Collections.Generic;
using AulaFSM.Enemy;
using AulaFSM.Visuals;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>Estado em jogo de um objetivo.</summary>
    public class ObjectiveState
    {
        public ObjectiveDef Def;
        public int Progress;
        public int Target;
        public bool Done;
        public bool Revealed;
        public float CompletedAt = -99f;
        public float RevealedAt = -99f;

        public bool Optional => Def.optional;
        public string Title => Def.title;
        public bool ShowCount => Target > 1;
    }

    /// <summary>
    /// Missão do nível em curso. Os sistemas do jogo apenas COMUNICAM o que aconteceu
    /// (Report: "terminal hackeado", "guarda eliminado", "cartão apanhado"…) e o gestor atualiza
    /// os objetivos, revela objetivos escondidos, aplica efeitos e decide quando a missão está cumprida.
    /// Assim é possível criar missões novas só com dados (LevelData.Mission — ver Game/CampaignLibrary.cs e os LevelAssets).
    /// </summary>
    public class MissionManager : MonoBehaviour
    {
        public static MissionManager Instance { get; private set; }

        public MissionDef Def { get; private set; }
        public readonly List<ObjectiveState> Objectives = new List<ObjectiveState>();
        public float LastProgressTime { get; private set; } = -99f;

        // Estado do nível
        public bool Blackout { get; private set; }
        private readonly HashSet<string> _keycards = new HashSet<string>();
        public IReadOnlyCollection<string> Keycards => _keycards;

        /// <summary>(objetivo) — concluído / revelado. Usado pelo HUD.</summary>
        public event Action<ObjectiveState> ObjectiveCompleted;
        public event Action<ObjectiveState> ObjectiveRevealed;

        private void Awake() => Instance = this;

        /// <summary>Objetivos "entrar na zona X": verificados pela sala onde o jogador está.</summary>
        private void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsPlaying || gm.Player == null) return;
            var room = LevelLayout.RoomAt(gm.Player.transform.position);
            foreach (var o in Objectives)
                if (!o.Done && o.Def.type == ObjectiveType.ReachZone && o.Def.tag.Length > 0 && o.Def.tag[0] == room.Zone)
                {
                    Report(ObjectiveType.ReachZone, o.Def.tag);
                    break;
                }
        }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        // ================================================================== Arranque
        /// <summary>Chamado depois de o nível estar construído (guardas, objetos e diamantes já existem).</summary>
        public void Init(MissionDef def)
        {
            Def = def;
            Objectives.Clear();
            foreach (var d in def.objectives)
            {
                var o = new ObjectiveState { Def = d, Target = d.count > 0 ? d.count : AutoCount(d) };
                o.Revealed = string.IsNullOrEmpty(d.revealedBy);
                if (o.Revealed) o.RevealedAt = -99f;
                Objectives.Add(o);
            }
            RefreshTargets();
        }

        /// <summary>Quantos objetos/guardas do nível satisfazem o objetivo (quando count = 0).</summary>
        private static int AutoCount(ObjectiveDef d)
        {
            int n = 0;
            switch (d.type)
            {
                case ObjectiveType.EliminateAll: return Mathf.Max(1, EnemyAI.All.Count);
                case ObjectiveType.EliminateTarget:
                    foreach (var e in EnemyAI.All) if (e.TargetTag == d.tag) n++;
                    return Mathf.Max(1, n);
                case ObjectiveType.CollectGems:
                    return Mathf.Max(1, UnityEngine.Object.FindObjectsByType<Crystal>(FindObjectsSortMode.None).Length);
                case ObjectiveType.StealKeycard:
                    return 1; // basta UM cartão com esse id
                case ObjectiveType.Extract:
                case ObjectiveType.ReachZone:
                    return 1;
            }
            foreach (var it in Interactable.All)
                if (it.ObjectiveKind == d.type && (string.IsNullOrEmpty(d.tag) || it.Tag == d.tag)) n++;
            return Mathf.Max(1, n);
        }

        /// <summary>Marca nos interativos/guardas se são alvo de um objetivo visível e por concluir (marcadores no HUD).</summary>
        private void RefreshTargets()
        {
            foreach (var it in Interactable.All) it.IsObjectiveTarget = false;
            foreach (var o in Objectives)
            {
                if (o.Done || !o.Revealed) continue;
                foreach (var it in Interactable.All)
                    if (!it.Completed && it.ObjectiveKind == o.Def.type && (string.IsNullOrEmpty(o.Def.tag) || it.Tag == o.Def.tag))
                        it.IsObjectiveTarget = true;
            }
        }

        // ================================================================== Progresso
        /// <summary>Um sistema do jogo comunica que algo aconteceu (ex.: Report(Hack, "central")).</summary>
        public void Report(ObjectiveType type, string tag = "", int amount = 1)
        {
            foreach (var o in Objectives)
            {
                if (o.Done || o.Def.type != type) continue;
                if (!string.IsNullOrEmpty(o.Def.tag) && o.Def.tag != tag) continue;
                o.Progress = Mathf.Min(o.Target, o.Progress + amount);
                LastProgressTime = Time.time;
                if (o.Progress >= o.Target) Complete(o);
            }
            RefreshTargets();
        }

        private void Complete(ObjectiveState o)
        {
            if (o.Done) return;
            o.Done = true;
            o.CompletedAt = Time.unscaledTime;
            if (!o.Revealed) { o.Revealed = true; o.RevealedAt = Time.unscaledTime; }
            LastProgressTime = Time.time;
            ObjectiveCompleted?.Invoke(o);
            Sfx.Play(Sfx.UiConfirm, o.Def.important ? 0.9f : 0.6f, o.Optional ? 1.2f : 1f, 0f);

            // Objetivos escondidos que este revela
            foreach (var other in Objectives)
                if (!other.Revealed && other.Def.revealedBy == o.Def.id) Reveal(other);
        }

        public void Reveal(string objectiveId)
        {
            foreach (var o in Objectives) if (o.Def.id == objectiveId && !o.Revealed) Reveal(o);
            RefreshTargets();
        }

        private void Reveal(ObjectiveState o)
        {
            o.Revealed = true;
            o.RevealedAt = Time.unscaledTime;
            ObjectiveRevealed?.Invoke(o);
            if (o.Progress >= o.Target && !o.Done) Complete(o); // já tinha sido feito antes de ser revelado
        }

        // ------------------------------------------------------------------ Consultas
        /// <summary>Todos os objetivos obrigatórios concluídos → missão cumprida.</summary>
        public bool AllRequiredDone
        {
            get
            {
                foreach (var o in Objectives) if (!o.Optional && !o.Done) return false;
                return true;
            }
        }

        /// <summary>A saída abre quando todos os obrigatórios EXCETO a fuga estão feitos (e a fuga já é conhecida).</summary>
        public bool ExtractionReady
        {
            get
            {
                bool hasExtract = false;
                foreach (var o in Objectives)
                {
                    if (o.Def.type == ObjectiveType.Extract) { hasExtract = true; if (!o.Revealed) return false; continue; }
                    if (!o.Optional && !o.Done) return false;
                }
                return hasExtract;
            }
        }

        public int OptionalTotal { get { int n = 0; foreach (var o in Objectives) if (o.Optional) n++; return n; } }
        public int OptionalDone { get { int n = 0; foreach (var o in Objectives) if (o.Optional && o.Done) n++; return n; } }

        /// <summary>Próximo objetivo a destacar: o primeiro obrigatório visível por concluir.</summary>
        public ObjectiveState Next
        {
            get
            {
                foreach (var o in Objectives) if (o.Revealed && !o.Done && !o.Optional) return o;
                foreach (var o in Objectives) if (o.Revealed && !o.Done) return o;
                return null;
            }
        }

        // ================================================================== Eventos do jogo
        public void OnGuardKilled(EnemyAI guard)
        {
            Report(ObjectiveType.EliminateAll);
            if (!string.IsNullOrEmpty(guard.TargetTag)) Report(ObjectiveType.EliminateTarget, guard.TargetTag);
            if (!string.IsNullOrEmpty(guard.KeycardId))
                Keycard.Drop(guard.transform.position + guard.transform.right * 0.6f, guard.KeycardId);
        }

        public void OnGemCollected() => Report(ObjectiveType.CollectGems);

        public bool HasKeycard(string id) => !string.IsNullOrEmpty(id) && _keycards.Contains(id);

        public void AddKeycard(string id)
        {
            if (string.IsNullOrEmpty(id) || !_keycards.Add(id)) return;
            Report(ObjectiveType.StealKeycard, id);
        }

        // ================================================================== Efeitos (terminais, sabotagens)
        public void ApplyEffect(EffectType effect, string target, Vector3 origin)
        {
            switch (effect)
            {
                case EffectType.OpenDoors:
                    foreach (var it in Interactable.All)
                        if (it is SecurityDoor door && (string.IsNullOrEmpty(target) ? string.IsNullOrEmpty(door.RequiredKeycard) : door.Tag == target))
                            door.Unlock(true);
                    break;
                case EffectType.DisableCameras:
                    foreach (var it in Interactable.All)
                        if (it is SecurityCamera cam && (string.IsNullOrEmpty(target) || cam.Tag == target)) cam.Disable("TERMINAL");
                    break;
                case EffectType.Blackout:
                    StartBlackout(origin);
                    break;
                case EffectType.JamRadio:
                    GuardSquad.RadioJammed = true;
                    Popups.Show(origin + Vector3.up * 2.6f, "COMUNICAÇÕES CORTADAS", Ui_Accent, 26);
                    break;
                case EffectType.RevealObjective:
                    Reveal(target);
                    break;
                case EffectType.RevealCarriers:
                    foreach (var e in EnemyAI.All) if (!string.IsNullOrEmpty(e.KeycardId)) e.IsMarked = true;
                    Popups.Show(origin + Vector3.up * 2.6f, "PORTADOR DO CARTÃO LOCALIZADO", Ui_Accent, 24);
                    break;
                case EffectType.Distraction:
                    Distraction(origin, 12f);
                    break;
            }
        }

        private static readonly Color Ui_Accent = new Color(0.95f, 0.33f, 0.24f);

        /// <summary>Ruído forte: os guardas próximos (que ainda não estão em combate) vão ver o que se passa.</summary>
        public static void Distraction(Vector3 position, float radius)
        {
            foreach (var e in EnemyAI.All)
                if (e != null && !e.Health.IsDead && Vector3.Distance(e.transform.position, position) <= radius)
                    e.Hear(position);
        }

        /// <summary>
        /// Corte de energia: a luz ambiente quase desaparece, as câmaras desligam-se, os guardas veem menos
        /// (só com as lanternas) e os mais próximos vão investigar o gerador.
        /// </summary>
        private void StartBlackout(Vector3 origin)
        {
            if (Blackout) return;
            Blackout = true;
            GuardSquad.VisionMultiplier = 0.65f;
            foreach (var it in Interactable.All) if (it is SecurityCamera cam) cam.Disable("SEM ENERGIA");
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) l.intensity *= 0.25f;
            RenderSettings.ambientLight *= 0.45f;
            Distraction(origin, 14f);
            CameraFollow.Shake(0.25f, 0.15f);
            Sfx.Play(Sfx.Lose, 0.35f, 0.6f, 0f);
            Popups.Show(origin + Vector3.up * 4.2f, "BLACKOUT", Ui_Accent, 40);
        }
    }
}
