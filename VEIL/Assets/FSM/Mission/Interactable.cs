using System.Collections.Generic;
using AulaFSM.Player;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>
    /// Base de todos os objetos com que o jogador interage (terminais, câmaras, portas, cartões,
    /// equipamentos, informação, saída). O jogador clica no objeto → vai até ele → ao chegar ao
    /// alcance entra no estado "Interagir" da sua FSM, que chama Begin/Tick/Cancel daqui.
    ///
    /// Interações "de segurar" (HoldTime) enchem uma barra; o terminal substitui isto por um minijogo.
    /// Se o jogador for atingido ou clicar noutro sítio, a interação é cancelada (o progresso fica guardado).
    /// </summary>
    public abstract class Interactable : MonoBehaviour
    {
        public static readonly List<Interactable> All = new List<Interactable>();

        [Tooltip("Tag usada pelos objetivos e efeitos da missão.")]
        public string Tag = "";
        [Tooltip("Nome mostrado ao jogador.")]
        public string Label = "";
        public float interactRadius = 1.7f;

        public bool Completed { get; protected set; }
        public bool InProgress { get; private set; }
        public float Progress { get; protected set; }
        /// <summary>É alvo de um objetivo visível e por concluir (o HUD mostra um marcador).</summary>
        public bool IsObjectiveTarget { get; set; }

        /// <summary>Tipo de objetivo que este objeto alimenta.</summary>
        public abstract ObjectiveType ObjectiveKind { get; }
        public virtual string Verb => "INTERAGIR";
        /// <summary>Segundos de interação (barra). 0 = imediato.</summary>
        public virtual float HoldTime => 1.5f;
        /// <summary>Animação da personagem: 0 = teclado/terminal, 1 = procurar/apanhar, 2 = manipular equipamento.</summary>
        public virtual int AnimationType => 0;
        /// <summary>O jogador pode clicar para interagir (os de "apanhar ao passar" também aceitam o clique para ir lá).</summary>
        public virtual bool Clickable => !Completed;
        /// <summary>Precisa do estado "Interagir" (false = conclui-se ao passar por cima).</summary>
        public virtual bool NeedsInteraction => true;
        public virtual Vector3 MarkerPoint => transform.position + Vector3.up * 2.4f;
        /// <summary>Cor do marcador (destaque por omissão).</summary>
        public virtual bool MarkerAvailable => !Completed;

        protected virtual void OnEnable() => All.Add(this);
        protected virtual void OnDisable() => All.Remove(this);

        /// <summary>Aplica a configuração da missão (tag, nome…).</summary>
        public virtual void Configure(PropDef def, string defaultLabel)
        {
            Tag = def != null ? def.TagOrKey : "";
            Label = def != null && !string.IsNullOrEmpty(def.label) ? def.label : defaultLabel;
        }

        /// <summary>Pode começar agora? Se não, "reason" explica porquê (mostrado ao jogador).</summary>
        public virtual bool CanStart(PlayerController player, out string reason)
        {
            reason = null;
            return !Completed;
        }

        public virtual void Begin(PlayerController player) => InProgress = true;

        /// <summary>Avança a interação. Devolve true quando terminou.</summary>
        public virtual bool Tick(PlayerController player, float dt)
        {
            Progress = HoldTime <= 0f ? 1f : Mathf.Min(1f, Progress + dt / HoldTime);
            if (Progress < 1f) return false;
            Finish(player);
            return true;
        }

        /// <summary>Interrompida (atingido, clicou noutro sítio). O progresso já feito mantém-se.</summary>
        public virtual void Cancel() => InProgress = false;

        protected void Finish(PlayerController player)
        {
            InProgress = false;
            Completed = true;
            Progress = 1f;
            OnCompleted(player);
        }

        protected abstract void OnCompleted(PlayerController player);

        protected void ReportObjective() => MissionManager.Instance?.Report(ObjectiveKind, Tag);

        /// <summary>Distância horizontal até ao jogador.</summary>
        public float FlatDistance(Vector3 p)
        {
            Vector3 d = p - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        /// <summary>Interativo mais próximo de um ponto do chão (para cliques com tolerância).</summary>
        public static Interactable Nearest(Vector3 point, float maxDistance)
        {
            Interactable best = null;
            float bestD = maxDistance;
            foreach (var it in All)
            {
                if (it == null || !it.Clickable) continue;
                float d = it.FlatDistance(point);
                if (d < bestD) { bestD = d; best = it; }
            }
            return best;
        }
    }
}
