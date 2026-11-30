using System;
using UnityEngine;

namespace AulaFSM.Mission
{
    /// <summary>Tipos de objetivo suportados pelo sistema de missões (cada um é alimentado por um sistema do jogo).</summary>
    public enum ObjectiveType
    {
        EliminateAll,      // eliminar todos os guardas
        EliminateTarget,   // eliminar um guarda específico (alvo de alto valor) — "tag" = tag do guarda
        CollectGems,       // recolher os diamantes
        CollectIntel,      // recolher documentos / ficheiros (IntelItem)
        Hack,              // hackear terminais (HackTerminal)
        DisableCameras,    // desativar câmaras de segurança (SecurityCamera)
        StealKeycard,      // obter cartões de acesso (Keycard)
        OpenDoor,          // abrir portas de segurança (SecurityDoor)
        Sabotage,          // sabotar equipamentos (SabotageTarget)
        Extract,           // chegar à saída assinalada (ExtractionZone)
        ReachZone          // entrar numa zona do mapa — "tag" = letra da zona (ex.: "r" receção)
    }

    /// <summary>O que acontece quando um interativo é concluído (terminal hackeado, equipamento sabotado…).</summary>
    public enum EffectType
    {
        None,
        OpenDoors,          // abre as portas com a tag "target" (vazio = todas as trancadas por terminal)
        DisableCameras,     // desliga as câmaras com a tag "target" (vazio = todas)
        Blackout,           // corta a energia: luzes, câmaras e visão dos guardas reduzidas
        JamRadio,           // corta as comunicações: os guardas deixam de pedir reforços por rádio
        RevealObjective,    // revela o objetivo com o id "target"
        RevealCarriers,     // assinala os guardas que transportam cartões de acesso
        Distraction         // ruído forte: os guardas próximos vão investigar
    }

    /// <summary>Definição de UM objetivo (editável no Inspector).</summary>
    [Serializable]
    public class ObjectiveDef
    {
        [Tooltip("Identificador único dentro da missão (usado por RevealObjective e 'revealedBy').")]
        public string id = "obj";
        [Tooltip("Texto mostrado ao jogador.")]
        public string title = "Objetivo";
        public ObjectiveType type;
        [Tooltip("Opcional: não é preciso para concluir o nível, mas conta para a classificação.")]
        public bool optional;
        [Tooltip("Só conta os objetos/guardas com esta tag (vazio = qualquer um do tipo).")]
        public string tag = "";
        [Tooltip("Quantidade necessária (0 = automático: todos os do nível com essa tag).")]
        public int count;
        [Tooltip("Fica escondido até o objetivo com este id ser concluído (ex.: ficheiros revelados por um hack).")]
        public string revealedBy = "";
        [Tooltip("Objetivo importante: mostra uma animação maior quando é concluído.")]
        public bool important;

        public ObjectiveDef() { }

        public ObjectiveDef(string id, string title, ObjectiveType type, bool optional = false, string tag = "",
            int count = 0, string revealedBy = "", bool important = false)
        {
            this.id = id; this.title = title; this.type = type; this.optional = optional;
            this.tag = tag; this.count = count; this.revealedBy = revealedBy; this.important = important;
        }
    }

    /// <summary>
    /// Configuração de um objeto do mapa. "key" = carácter do mapa + ordem de leitura (linha a linha),
    /// ex.: "T0" é o primeiro terminal, "D1" a segunda porta.
    /// </summary>
    [Serializable]
    public class PropDef
    {
        public string key = "T0";
        [Tooltip("Tag usada pelos objetivos e pelos efeitos (vazio = a própria key).")]
        public string tag = "";
        [Tooltip("Nome mostrado ao jogador (vazio = nome genérico do tipo).")]
        public string label = "";
        [Tooltip("Efeito quando é concluído (terminais, sabotagens).")]
        public EffectType effect;
        [Tooltip("Alvo do efeito (tag de portas/câmaras ou id de objetivo).")]
        public string effectTarget = "";
        [Tooltip("Portas: cartão necessário (ex.: \"A\"). Vazio = trancada até um terminal a abrir. Cartões: id do cartão.")]
        public string keycard = "";

        public PropDef() { }

        public PropDef(string key, string tag = "", string label = "", EffectType effect = EffectType.None,
            string effectTarget = "", string keycard = "")
        {
            this.key = key; this.tag = tag; this.label = label; this.effect = effect;
            this.effectTarget = effectTarget; this.keycard = keycard;
        }

        public string TagOrKey => string.IsNullOrEmpty(tag) ? key : tag;
    }

    /// <summary>Papel especial de um guarda (pela ordem em que aparece no mapa).</summary>
    [Serializable]
    public class GuardRoleDef
    {
        public int guardIndex;
        [Tooltip("Transporta este cartão de acesso (cai quando é eliminado).")]
        public string keycard = "";
        [Tooltip("Tag do alvo para objetivos EliminateTarget (vazio = não é alvo).")]
        public string targetTag = "";
        [Tooltip("Nome mostrado no marcador (ex.: \"COMANDANTE\").")]
        public string label = "";

        public GuardRoleDef() { }

        public GuardRoleDef(int guardIndex, string keycard = "", string targetTag = "", string label = "")
        {
            this.guardIndex = guardIndex; this.keycard = keycard; this.targetTag = targetTag; this.label = label;
        }
    }

    /// <summary>Uma missão completa (um nível): nome de código, objetivos, objetos e guardas especiais.</summary>
    [Serializable]
    public class MissionDef
    {
        public string codename = "OPERAÇÃO";
        [TextArea] public string briefing = "";
        public ObjectiveDef[] objectives = Array.Empty<ObjectiveDef>();
        public PropDef[] props = Array.Empty<PropDef>();
        public GuardRoleDef[] guards = Array.Empty<GuardRoleDef>();

        public PropDef Prop(string key)
        {
            foreach (var p in props) if (p.key == key) return p;
            return null;
        }

        public GuardRoleDef Guard(int index)
        {
            foreach (var g in guards) if (g.guardIndex == index) return g;
            return null;
        }
    }
}
