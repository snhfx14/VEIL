using AulaFSM.Mission;
using static AulaFSM.Mission.ObjectiveType;

namespace AulaFSM
{
    /// <summary>
    /// A campanha predefinida: 10 operações desenhadas À VOLTA dos objetivos (cada tarefa tem a sala certa:
    /// hacking → sala de servidores / gabinete, câmaras → centro de segurança, documentos → arquivo/escritório,
    /// sabotagem → sala elétrica / comunicações, fuga → saída de emergência).
    ///
    /// Curva de dificuldade (5 fases, 2 níveis cada):
    ///   1–2  INTRODUÇÃO     mapas pequenos, 2–3 guardas, rotas simples, muita cobertura, guardas lentos a reagir,
    ///                       sem investigação de cadáveres; aprende-se a eliminar, apanhar e interagir.
    ///   3–4  APRENDIZAGEM   hacking, cartões e portas, câmaras, sabotagem; 4–5 guardas; 3–5 objetivos.
    ///   5–6  INTERMÉDIO     instalações maiores e interligadas; os guardas investigam cadáveres; várias etapas.
    ///   7–8  AVANÇADO       várias zonas de segurança; hacking + sabotagem + cartões + informação; menos caminhos seguros.
    ///   9–10 ESPECIALISTA   objetivos interdependentes, muitas câmaras rápidas, rádio de longo alcance, atiradores,
    ///                       objetivos opcionais de alto risco.
    /// A dificuldade sobe pela arquitetura, pela combinação de objetivos e pela inteligência dos guardas
    /// (reação, alcance de visão/rádio, cadáveres, câmaras) — não por dano.
    /// </summary>
    public static class CampaignLibrary
    {
        /// <summary>Sobe sempre que os níveis predefinidos mudam (os assets antigos são substituídos pelo editor).</summary>
        public const int Version = 4;
        public const int LevelCount = 10;

        public static LevelData[] Defaults() => new[]
        {
            Armazem(), Docas(), Labirinto(), Fabrica(), Quartel(),
            Sede(), Laboratorio(), CentroDados(), BaseVigilancia(), Abismo()
        };

        // =====================================================================================
        // 1 · ARMAZÉM — tutorial: corredores de prateleiras (muita cobertura), 2 guardas com rotas simples.
        // =====================================================================================
        private static LevelData Armazem() => new LevelData
        {
            Name = "Armazém", Location = "Armazém 7 · zona portuária", DefaultZone = "w", DefaultZoneName = "ARMAZÉM 7",
            Hint = "Aproxima-te por trás ou por entre as prateleiras e elimina os guardas.",
            GuardViewDistance = 7.5f, GuardChaseSpeed = 3.8f, GuardConfirmTime = 0.4f, GuardReaction = 0.8f,
            CorpseInvestigation = false, RadioRange = 0.8f,
            Map = new[]
            {
                "...........W.G..",
                ".UUU.UUU...W.JI.",
                "...........W....",
                ".UUU.UUU...WW.WW",
                "E...............",
                ".UUU.UUU..##....",
                "..........##..o.",
                ".UUU.UUU.......G",
                "............E...",
                "..oo....##...BB.",
                "..G.....##...BB.",
                "................",
                ".......P........",
            },
            Rooms = new[] { "o 12,0 15,2 ESCRITÓRIO DO CAPATAZ", "d 0,11 15,12 CAIS DE CARGA" },
            Routes = new[] { "0,4 10,4", "12,8 15,8 15,6 12,6" },
            Mission = new MissionDef
            {
                codename = "PRIMEIRO CORTE",
                briefing = "Dois seguranças vigiam o armazém de um contrabandista. Aprende a mover-te entre as prateleiras e a eliminar sem seres visto.",
                objectives = new[]
                {
                    new ObjectiveDef("kill", "Eliminar os 2 guardas", EliminateAll),
                    new ObjectiveDef("intel", "Recolher a guia de transporte (escritório)", CollectIntel, optional: true),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[] { new PropDef("I0", label: "GUIA DE TRANSPORTE") }
            }
        };

        // =====================================================================================
        // 2 · DOCAS — terminal de contentores: o manifesto está no escritório portuário; a rampa de fuga é revelada depois.
        // =====================================================================================
        private static LevelData Docas() => new LevelData
        {
            Name = "Docas", Location = "Terminal de contentores Norte", DefaultZone = "d", DefaultZoneName = "TERMINAL DE CONTENTORES",
            Hint = "Os contentores tapam a visão; as caixas baixas não.",
            GuardViewDistance = 8f, GuardChaseSpeed = 4f, GuardConfirmTime = 0.35f, GuardReaction = 0.85f,
            CorpseInvestigation = false, RadioRange = 0.8f,
            Map = new[]
            {
                "......NNNN....NNNN",
                ".G....NNNN..F.NNNN",
                "..................",
                "..NNN....WWWWWWW..",
                "..NNN....W.J..IW..",
                ".........W.J...W..",
                "..oo.....WWW.WWW..",
                ".....E............",
                "NNN...##....NNN..G",
                "NNN...##....NNN...",
                "................E.",
                "..NNNN.....oo..NNN",
                ".G..........P..NNN",
                "..................",
                "Z.................",
            },
            Rooms = new[] { "o 10,4 14,5 ESCRITÓRIO PORTUÁRIO", "x 0,13 2,14 RAMPA DE EVACUAÇÃO" },
            Routes = new[] { "12,1 12,2 16,2 16,7 12,7", "5,7 8,7 8,2 2,2", "16,10 16,7 10,7" },
            Mission = new MissionDef
            {
                codename = "MARÉ BAIXA",
                briefing = "Um manifesto de carga prova o contrabando. Está no escritório portuário. Recupera-o e desaparece pela rampa a sudoeste.",
                objectives = new[]
                {
                    new ObjectiveDef("intel", "Recuperar o manifesto de carga", CollectIntel, important: true),
                    new ObjectiveDef("exit", "Escapar pela rampa de evacuação", Extract, revealedBy: "intel"),
                    new ObjectiveDef("kill", "Eliminar todos os guardas", EliminateAll, optional: true),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[] { new PropDef("I0", label: "MANIFESTO DE CARGA"), new PropDef("Z0", label: "RAMPA") }
            }
        };

        // =====================================================================================
        // 3 · LABIRINTO — arquivo subterrâneo: hacking no posto de segurança, cartão roubado, cofre central.
        // =====================================================================================
        private static LevelData Labirinto() => new LevelData
        {
            Name = "Labirinto", Location = "Arquivo subterrâneo do Banco Meridiano", DefaultZone = "a", DefaultZoneName = "ARQUIVO SUBTERRÂNEO",
            Hint = "O terminal do posto de segurança mostra quem tem o cartão.",
            GuardViewDistance = 8.5f, GuardChaseSpeed = 4.3f, GuardConfirmTime = 0.3f, GuardReaction = 0.9f,
            CorpseInvestigation = false, RadioRange = 1f,
            Map = new[]
            {
                "....W...........G..Z",
                ".T..W..AAA..AAA.....",
                ".M.......E..........",
                "WW.WW..AAA..AAA..F..",
                "....................",
                "..AA..AA..AA..AA..AA",
                "....................",
                "..AA.......E....AA..",
                ".......WWDDWW.......",
                ".G.....W.I..W.......",
                "..AA...W..H.W..AA...",
                ".......W....W....G..",
                "..AA...WWWWWW..AA...",
                "....................",
                "..oo....P.......oo..",
                ".G..................",
            },
            Rooms = new[] { "c 0,0 3,2 POSTO DE SEGURANÇA", "v 8,9 11,11 COFRE", "x 17,0 19,0 ESCADA DE SERVIÇO", "h 0,13 19,15 ÁTRIO DE ENTRADA" },
            Routes = new[] { "9,2 17,2 17,4 6,4 6,2", "17,3 18,11 13,11 13,6", "11,7 4,7 4,4 15,4 15,7", "10,10" },
            Mission = new MissionDef
            {
                codename = "COFRE",
                briefing = "Os ficheiros do banco estão no cofre central. Um dos guardas da ronda tem o cartão de acesso; o terminal do posto de segurança localiza-o.",
                objectives = new[]
                {
                    new ObjectiveDef("card", "Roubar o cartão de acesso", StealKeycard, tag: "A"),
                    new ObjectiveDef("door", "Abrir o cofre", OpenDoor, tag: "vault", count: 1),
                    new ObjectiveDef("intel", "Recuperar os ficheiros do cofre", CollectIntel, important: true),
                    new ObjectiveDef("exit", "Escapar pela escada de serviço", Extract),
                    new ObjectiveDef("hack", "Hackear o terminal de segurança", Hack, optional: true),
                    new ObjectiveDef("heavy", "Neutralizar o guarda do cofre", EliminateTarget, optional: true, tag: "vaultguard"),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[]
                {
                    new PropDef("D0", tag: "vault", label: "COFRE", keycard: "A"),
                    new PropDef("D1", tag: "vault", label: "COFRE", keycard: "A"),
                    new PropDef("T0", tag: "sec", label: "TERMINAL DE SEGURANÇA", effect: EffectType.RevealCarriers),
                    new PropDef("I0", label: "FICHEIROS DO COFRE"),
                    new PropDef("Z0", label: "ESCADA DE SERVIÇO"),
                },
                guards = new[] { new GuardRoleDef(0, keycard: "A"), new GuardRoleDef(3, targetTag: "vaultguard", label: "GUARDA DO COFRE") }
            }
        };

        // =====================================================================================
        // 4 · FÁBRICA — planta industrial: sala elétrica (gerador), escritório (cartão), câmaras na produção, saída de serviço.
        // =====================================================================================
        private static LevelData Fabrica() => new LevelData
        {
            Name = "Fábrica", Location = "Fábrica Kessler · setor de produção", DefaultZone = "p", DefaultZoneName = "PLANTA DE PRODUÇÃO",
            Hint = "Sem energia, as câmaras apagam-se e os guardas só têm as lanternas.",
            GuardViewDistance = 9f, GuardChaseSpeed = 4.5f, GuardConfirmTime = 0.25f, GuardReaction = 0.95f,
            CorpseInvestigation = false, RadioRange = 1f, CameraRange = 8.5f, CameraDetectTime = 1.1f,
            Map = new[]
            {
                ".G....Y.....Y..WQQQ...",
                "..S............W......",
                ".....##....##......X..",
                "........C......W..E...",
                "..oo...........WQQ....",
                "WWWWWW.........WWWWWWW",
                ".J...W..V....Y.......G",
                ".K...W................",
                "..J......B....B.....F.",
                "....EW....oooo........",
                "WWWWWW..Y.......WWWWWW",
                "......##........W.MMM.",
                "WDWW.......H.C........",
                "...W............W.G...",
                ".Z.W....o.......WWWWWW",
                "...W......P...........",
            },
            Rooms = new[] { "e 16,0 21,4 SALA ELÉTRICA", "o 0,6 4,9 ESCRITÓRIO DA FÁBRICA", "c 17,11 21,13 POSTO DE SEGURANÇA", "x 0,13 2,15 SAÍDA DE SERVIÇO" },
            Routes = new[] { "2,1 10,1", "18,3 20,1 20,4", "20,8 12,8 12,3 7,3 7,9 20,9", "4,9 4,6 1,8", "11,12 5,12" },
            Mission = new MissionDef
            {
                codename = "BLACKOUT",
                briefing = "Corta a energia na sala elétrica: as câmaras apagam-se e os guardas ficam só com as lanternas. O cartão da saída de serviço está no escritório.",
                objectives = new[]
                {
                    new ObjectiveDef("power", "Desativar o sistema de energia", Sabotage, tag: "power", important: true),
                    new ObjectiveDef("card", "Recuperar o cartão do escritório", StealKeycard, tag: "B"),
                    new ObjectiveDef("door", "Desbloquear a saída de serviço", OpenDoor, tag: "exitdoor"),
                    new ObjectiveDef("exit", "Escapar pela saída de serviço", Extract),
                    new ObjectiveDef("sniper", "Neutralizar o atirador", EliminateTarget, optional: true, tag: "sniper"),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[]
                {
                    new PropDef("X0", tag: "power", label: "GERADOR", effect: EffectType.Blackout),
                    new PropDef("K0", keycard: "B"),
                    new PropDef("D0", tag: "exitdoor", label: "SAÍDA DE SERVIÇO", keycard: "B"),
                    new PropDef("Z0", label: "SAÍDA"),
                },
                guards = new[] { new GuardRoleDef(0, targetTag: "sniper", label: "ATIRADOR") }
            }
        };

        // =====================================================================================
        // 5 · QUARTEL — posto de comando militar: centro de segurança (câmaras), sala de servidores (computador central),
        //     arquivo (ficheiros), comunicações. A partir daqui os guardas investigam cadáveres.
        // =====================================================================================
        private static LevelData Quartel() => new LevelData
        {
            Name = "Quartel", Location = "Posto de comando Delta · instalação militar", DefaultZone = "y", DefaultZoneName = "PÁTIO DO QUARTEL",
            Hint = "A partir de agora os guardas reparam nos corpos. Esconde as eliminações.",
            GuardViewDistance = 9.5f, GuardChaseSpeed = 4.7f, GuardConfirmTime = 0.22f, GuardReaction = 1f,
            CorpseInvestigation = true, RadioRange = 1.1f, CameraRange = 9f, CameraDetectTime = 1f,
            Map = new[]
            {
                "R.R.R..WWA.I.AWW..Q.X.Q.",
                "R.R.R..WWA...AWW........",
                "...T...WWA...AW....E....",
                "R.R.R..WWA...AWW........",
                "R.R.R..WWWWDWWWW........",
                "WWWWW.WW.......WWWW.WWWW",
                "............E...........",
                "o.o.o.o" + "W" + "....Y..." + "W" + ".MM.MM.",
                "G......" + "." + "..V....." + "W" + "......T",
                "o.o.o.o" + "W" + "..C....." + "." + "...F...",
                "....E.." + "W" + ".....Y.." + "W" + ".M.M.M.",
                "WWWWWWWW" + "...##..." + "WWWWWWWW",
                "...................C....",
                "..B.....oo....BB......G.",
                "..B..........S..........",
                ".G.....##........##.....",
                "...........E............",
                "P......................Z",
            },
            Rooms = new[]
            {
                "s 0,0 6,4 SALA DE SERVIDORES", "a 9,0 13,3 ARQUIVO MILITAR", "m 16,0 23,4 SALA DE COMUNICAÇÕES",
                "h 0,6 23,6 CORREDOR CENTRAL", "b 0,7 6,10 CASERNA", "c 17,7 23,10 CENTRO DE SEGURANÇA", "x 21,16 23,17 PORTÃO DAS TRASEIRAS"
            },
            Routes = new[] { "19,2 22,3 17,3", "1,6 22,6", "17,8 22,8 22,9 17,9", "4,10 1,8 6,8", "13,14 20,14 20,12 8,12", "8,16 20,16" },
            Mission = new MissionDef
            {
                codename = "SILENT BREACH",
                briefing = "Desliga a vigilância no centro de segurança, entra na sala de servidores e usa o computador central para abrir o arquivo. Ninguém pode saber que estiveste lá.",
                objectives = new[]
                {
                    new ObjectiveDef("cams", "Desativar as 2 câmaras de segurança", DisableCameras, count: 2),
                    new ObjectiveDef("hack", "Hackear o computador central", Hack, tag: "central", important: true),
                    new ObjectiveDef("intel", "Recuperar os ficheiros do arquivo", CollectIntel, revealedBy: "hack", important: true),
                    new ObjectiveDef("exit", "Escapar pelo portão das traseiras", Extract),
                    new ObjectiveDef("cmd", "Neutralizar o comandante", EliminateTarget, optional: true, tag: "commander"),
                    new ObjectiveDef("comms", "Cortar as comunicações", Sabotage, optional: true, tag: "comms"),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[]
                {
                    new PropDef("T0", tag: "central", label: "COMPUTADOR CENTRAL", effect: EffectType.OpenDoors, effectTarget: "archive"),
                    new PropDef("T1", tag: "sec", label: "CONSOLA DAS CÂMARAS", effect: EffectType.DisableCameras),
                    new PropDef("D0", tag: "archive", label: "ARQUIVO"),
                    new PropDef("X0", tag: "comms", label: "ANTENA DE COMUNICAÇÕES", effect: EffectType.JamRadio),
                    new PropDef("I0", label: "FICHEIROS DO ARQUIVO"),
                    new PropDef("Z0", label: "PORTÃO"),
                },
                guards = new[] { new GuardRoleDef(4, targetTag: "commander", label: "COMANDANTE") }
            }
        };

        // =====================================================================================
        // 6 · SEDE — edifício empresarial: garagem → receção → corredor executivo; gabinete do CEO (cartão),
        //     arquivo confidencial (aberto pelo computador do CEO), centro de segurança, heliporto.
        // =====================================================================================
        private static LevelData Sede() => new LevelData
        {
            Name = "Sede", Location = "Sede da Halvorsen Corp · piso executivo", DefaultZone = "h", DefaultZoneName = "CORREDOR EXECUTIVO",
            Hint = "O diretor de segurança faz a ronda no corredor com o cartão do gabinete.",
            GuardViewDistance = 9.5f, GuardChaseSpeed = 4.8f, GuardConfirmTime = 0.2f, GuardReaction = 1f,
            CorpseInvestigation = true, RadioRange = 1.15f, CameraRange = 9f, CameraDetectTime = 0.95f,
            Map = new[]
            {
                "M.M.M." + "WW" + "..A.A.." + "WW" + "A.A.A" + "W" + "..Z",
                "......" + "WW" + "......." + "WW" + "....." + "W" + "...",
                "..T..." + "WW" + "...T.E." + "WW" + "..I.." + "W" + "...",
                "......" + "WW" + "......." + "WW" + "A.A.A" + "W" + "...",
                "...F.." + "WW" + "J.....J" + "WW" + "....." + "W" + "...",
                "WWW" + "." + "WWWWWWW" + "D" + "WWWWWWW" + "D" + "WWWW" + "." + "W",
                "..........E..............C",
                "Y.....Y.....Y.....Y.....Y.",
                "WWWW" + ".." + "WWWWWWW" + "." + "WWWWWW" + ".." + "WWWW",
                ".JJ....Y...C" + "W" + ".J.J.J.J.J.J.",
                "......E....." + "W" + ".......H.....",
                "..G........." + "." + ".J.J.J.J.J.J.",
                "Y...Y...Y..." + "W" + "......G......",
                "WWWWW" + ".." + "WWWWWWWWWWWWW" + "." + "WWWWW",
                "..V....V....V....V....V...",
                "..........C.......F.......",
                "..V....V....V....V....V..G",
                "P.........................",
            },
            Rooms = new[]
            {
                "c 0,0 5,4 CENTRO DE SEGURANÇA", "o 8,0 14,4 GABINETE DO CEO", "a 17,0 21,4 ARQUIVO CONFIDENCIAL",
                "x 23,0 25,4 ACESSO AO HELIPORTO", "r 0,9 11,12 RECEÇÃO", "o 13,9 25,12 OPEN SPACE", "y 0,14 25,17 GARAGEM"
            },
            Routes = new[] { "13,2 13,4 9,4 9,1", "3,4 1,3 5,1", "1,6 24,6", "6,10 1,10 3,12 10,11", "20,10 14,10 14,12 24,12 24,10", "6,15 24,15" },
            Mission = new MissionDef
            {
                codename = "CONSELHO SOMBRA",
                briefing = "A administração da Halvorsen esconde contratos de armamento. Entra pela garagem, rouba o cartão do diretor de segurança e usa o computador do CEO para abrir o arquivo.",
                objectives = new[]
                {
                    new ObjectiveDef("enter", "Entrar na sede pela garagem", ReachZone, tag: "r"),
                    new ObjectiveDef("card", "Roubar o cartão do diretor de segurança", StealKeycard, tag: "E"),
                    new ObjectiveDef("door", "Entrar no gabinete do CEO", OpenDoor, tag: "ceo"),
                    new ObjectiveDef("hack", "Hackear o computador do CEO", Hack, tag: "ceo", important: true),
                    new ObjectiveDef("intel", "Recuperar os contratos do arquivo", CollectIntel, revealedBy: "hack", important: true),
                    new ObjectiveDef("exit", "Escapar pelo heliporto", Extract),
                    new ObjectiveDef("cams", "Desligar as câmaras (centro de segurança)", DisableCameras, optional: true),
                    new ObjectiveDef("chief", "Neutralizar o chefe da guarda", EliminateTarget, optional: true, tag: "chief"),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[]
                {
                    new PropDef("T0", tag: "sec", label: "CONSOLA DE SEGURANÇA", effect: EffectType.DisableCameras),
                    new PropDef("T1", tag: "ceo", label: "COMPUTADOR DO CEO", effect: EffectType.OpenDoors, effectTarget: "archive"),
                    new PropDef("D0", tag: "ceo", label: "GABINETE DO CEO", keycard: "E"),
                    new PropDef("D1", tag: "archive", label: "ARQUIVO"),
                    new PropDef("I0", label: "CONTRATOS"),
                    new PropDef("Z0", label: "HELIPORTO"),
                },
                guards = new[] { new GuardRoleDef(2, keycard: "E", label: "DIRETOR DE SEGURANÇA"), new GuardRoleDef(4, targetTag: "chief", label: "CHEFE DA GUARDA") }
            }
        };

        // =====================================================================================
        // 7 · LABORATÓRIO — instalação de investigação: balneários (cartão), laboratório principal, laboratório
        //     de contenção (amostra), sala de servidores (destruir dados), centro de segurança, saída de emergência.
        // =====================================================================================
        private static LevelData Laboratorio() => new LevelData
        {
            Name = "Laboratório", Location = "Laboratório Biogenix · nível -1", DefaultZone = "h", DefaultZoneName = "CORREDOR DE SERVIÇO",
            Hint = "Destruir o servidor faz barulho: escolhe bem o momento.",
            GuardViewDistance = 10f, GuardChaseSpeed = 4.9f, GuardConfirmTime = 0.18f, GuardReaction = 1.05f,
            CorpseInvestigation = true, RadioRange = 1.25f, CameraRange = 9.5f, CameraDetectTime = 0.9f,
            Map = new[]
            {
                "Z..." + "W" + ".." + "W" + "L....L" + "W" + "." + "W" + "R.R.R.R.R",
                "...." + "W" + ".." + "W" + "..I..." + "W" + "." + "W" + ".G.......",
                "...." + "W" + ".." + "W" + "L..E.L" + "W" + "." + "." + "R.R.X.R.R",
                "WW.WW" + ".." + "W" + "......" + "W" + "." + "W" + "..H......",
                "......." + "WWW" + "D" + "WWWW" + "." + "WWWWWW.WWW",
                "...........E..............",
                "Y......Y......Y......Y....",
                "WWW.WWWWW.....WWWWW.WWWWWW",
                "A.A.A." + "W" + "L.L.L.L.L.L" + "W" + "M.M.M..",
                ".K...." + "W" + ".....C....." + "." + ".....F.",
                "......" + "." + "L.L.L.L.L.L" + "W" + "..T....",
                "E....." + "W" + "....E......" + "W" + "M.M.M..",
                "WWWWWW" + "W" + "WWW.....WWW" + "W" + "WWW.WWW",
                ".....C..............C.....",
                "..oo...##....##...oo..G...",
                "..........S...............",
                ".G....##.......##.........",
                "P.........................",
            },
            Rooms = new[]
            {
                "x 0,0 3,2 SAÍDA DE EMERGÊNCIA", "l 8,0 13,3 LABORATÓRIO DE CONTENÇÃO", "s 17,0 25,3 SALA DE SERVIDORES",
                "o 0,8 5,11 BALNEÁRIOS", "l 7,8 17,11 LABORATÓRIO PRINCIPAL", "c 19,8 25,11 CENTRO DE SEGURANÇA", "w 0,13 25,17 DESCONTAMINAÇÃO"
            },
            Routes = new[] { "11,2 9,1 12,3", "19,3 24,3 24,1 18,1", "0,5 25,5", "24,9 20,9 20,11 24,11", "0,11 0,9 5,9 5,11", "11,11 8,9 16,9 16,11", "10,15 22,15" },
            Mission = new MissionDef
            {
                codename = "PROJETO HÉLIX",
                briefing = "A Biogenix desenvolve um agente biológico. Recolhe a amostra HX-7 no laboratório de contenção e destrói o servidor com a investigação antes de saíres.",
                objectives = new[]
                {
                    new ObjectiveDef("card", "Obter o cartão de acesso (balneários)", StealKeycard, tag: "L"),
                    new ObjectiveDef("door", "Entrar no laboratório de contenção", OpenDoor, tag: "contain"),
                    new ObjectiveDef("intel", "Recolher a amostra HX-7", CollectIntel, important: true),
                    new ObjectiveDef("server", "Destruir o servidor de investigação", Sabotage, tag: "server", important: true),
                    new ObjectiveDef("exit", "Escapar pela saída de emergência", Extract),
                    new ObjectiveDef("cams", "Desligar as câmaras na consola de segurança", Hack, optional: true, tag: "sec"),
                    new ObjectiveDef("chief", "Neutralizar o chefe de segurança", EliminateTarget, optional: true, tag: "chief"),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[]
                {
                    new PropDef("K0", keycard: "L", label: "CARTÃO DO LABORATÓRIO"),
                    new PropDef("D0", tag: "contain", label: "CONTENÇÃO", keycard: "L"),
                    new PropDef("I0", label: "AMOSTRA HX-7"),
                    new PropDef("X0", tag: "server", label: "SERVIDOR DE INVESTIGAÇÃO", effect: EffectType.Distraction),
                    new PropDef("T0", tag: "sec", label: "CONSOLA DE SEGURANÇA", effect: EffectType.DisableCameras),
                    new PropDef("Z0", label: "SAÍDA DE EMERGÊNCIA"),
                },
                guards = new[] { new GuardRoleDef(6, targetTag: "chief", label: "CHEFE DE SEGURANÇA") }
            }
        };

        // =====================================================================================
        // 8 · CENTRO DE DADOS — complexo tecnológico: duas salas de servidores, sala elétrica (energia),
        //     centro de operações (abre o núcleo), núcleo de dados (servidor principal), comunicações.
        //     Caminho alternativo: o núcleo abre com o cartão do administrador OU a partir do centro de operações.
        // =====================================================================================
        private static LevelData CentroDados() => new LevelData
        {
            Name = "Centro de Dados", Location = "Centro de dados Aurora · ala técnica", DefaultZone = "h", DefaultZoneName = "CORREDOR TÉCNICO",
            Hint = "O núcleo abre com o cartão do administrador ou a partir do centro de operações.",
            GuardViewDistance = 10f, GuardChaseSpeed = 5f, GuardConfirmTime = 0.16f, GuardReaction = 1.1f,
            CorpseInvestigation = true, RadioRange = 1.25f, CameraRange = 9.5f, CameraDetectTime = 0.85f,
            Map = new[]
            {
                "Z..Q.XW" + "." + "............" + "W" + "RR.T.RR",
                "......W" + "." + "RRRRR..RRRRR" + "W" + ".......",
                "......W" + "." + ".....E......" + "W" + ".R...R.",
                "Q......" + "." + "RRRRR..RRRRR" + "W" + "...H...",
                "......W" + "." + "............" + "W" + ".R...R.",
                "..G...W" + "." + "RRRRR..RRRRR" + "W" + "...I...",
                "WWWWWWW" + "." + "............" + "W" + "R.....R",
                "..........C........." + "WWWWDWWW",
                ".S..........................",
                "QQ.QQ." + "W" + "." + "RRRRR..RRRRR" + "W" + "M.M.M.M",
                "......" + "." + "." + "....F......." + "." + "C......",
                "..X..." + "W" + "." + "RRRRR..RRRRR" + "W" + "...T...",
                "E....." + "W" + "." + "............" + "W" + "M.M.E.M",
                "QQ..QQ" + "W" + "." + "RRRRR..RRRRR" + "W" + ".......",
                "WWWWWWW" + "." + "....C......." + "WWWWWWWW",
                "WWWW" + "...." + "WWWWW" + ".." + "WWWWW" + "...." + "WWWW",
                "..V.....##.......##.....V...",
                ".....E..........C.........G.",
                ".G...oo.......##.......oo...",
                "P...........................",
            },
            Rooms = new[]
            {
                "m 0,0 5,5 COMUNICAÇÕES · SAÍDA DO TELHADO", "s 8,0 19,6 SALA DE SERVIDORES A", "v 21,0 27,6 NÚCLEO DE DADOS",
                "e 0,9 5,13 SALA ELÉTRICA", "s 8,9 19,13 SALA DE SERVIDORES B", "c 21,9 27,13 CENTRO DE OPERAÇÕES", "w 0,16 27,19 DOCA DE CARGA"
            },
            Routes = new[] { "13,2 8,2 8,6 19,6 19,2", "23,2 23,5", "1,8 26,8", "12,10 19,12 8,14 8,10", "0,12 4,10 4,12", "25,12 22,10 26,10 22,13", "8,17 24,17 24,19 10,19" },
            Mission = new MissionDef
            {
                codename = "NÓ ZERO",
                briefing = "O servidor principal do Aurora guarda a chave de encriptação de uma rede inteira. Corta a energia, entra no núcleo e copia o disco.",
                objectives = new[]
                {
                    new ObjectiveDef("power", "Cortar a energia da instalação", Sabotage, tag: "power", important: true),
                    new ObjectiveDef("door", "Aceder ao núcleo de dados", OpenDoor, tag: "core"),
                    new ObjectiveDef("hack", "Hackear o servidor principal", Hack, tag: "central", important: true),
                    new ObjectiveDef("intel", "Recuperar o disco de encriptação", CollectIntel, revealedBy: "hack", important: true),
                    new ObjectiveDef("exit", "Escapar pelo telhado", Extract),
                    new ObjectiveDef("card", "Roubar o cartão do administrador", StealKeycard, optional: true, tag: "N"),
                    new ObjectiveDef("comms", "Cortar as comunicações", Sabotage, optional: true, tag: "comms"),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[]
                {
                    new PropDef("T0", tag: "central", label: "SERVIDOR PRINCIPAL"),
                    new PropDef("T1", tag: "noc", label: "CONSOLA DE OPERAÇÕES", effect: EffectType.OpenDoors, effectTarget: "core"),
                    new PropDef("X0", tag: "comms", label: "ANTENA", effect: EffectType.JamRadio),
                    new PropDef("X1", tag: "power", label: "GERADOR PRINCIPAL", effect: EffectType.Blackout),
                    new PropDef("D0", tag: "core", label: "NÚCLEO", keycard: "N"),
                    new PropDef("I0", label: "DISCO DE ENCRIPTAÇÃO"),
                    new PropDef("Z0", label: "SAÍDA DO TELHADO"),
                },
                guards = new[] { new GuardRoleDef(5, keycard: "N", label: "ADMINISTRADOR") }
            }
        };

        // =====================================================================================
        // 9 · BASE DE VIGILÂNCIA — instalação militar: perímetro com atirador, centro de vigilância (câmaras),
        //     gabinete do comando (computador + comandante), arsenal (planos), geradores, radar.
        // =====================================================================================
        private static LevelData BaseVigilancia() => new LevelData
        {
            Name = "Base Falcão", Location = "Base de vigilância Falcão · fronteira norte", DefaultZone = "h", DefaultZoneName = "CORREDOR DA BASE",
            Hint = "Cinco câmaras e rádio de longo alcance: um alarme chega a toda a base.",
            GuardViewDistance = 10.5f, GuardChaseSpeed = 5.2f, GuardConfirmTime = 0.14f, GuardReaction = 1.15f,
            CorpseInvestigation = true, RadioRange = 1.5f, CameraRange = 10f, CameraDetectTime = 0.75f,
            Map = new[]
            {
                "A.A.A.A" + "WW" + "J...A...J" + "WW" + "Q.Q.X.Q.Q.",
                "...I..." + "WW" + "........." + "WW" + "..........",
                "A.A.A.A" + "WW" + "....T...." + "WW" + "....E.....",
                "......." + "WW" + "..S......" + "WW" + "..........",
                "A.A.A.A" + "WW" + "J.......J" + "WW" + "Q.Q...Q.Q.",
                "......." + "WW" + "........." + "WW" + ".....C....",
                ".G....." + "WW" + "........." + "WW" + ".........G",
                "WWW" + "D" + "WWWWW" + "WWWW" + "D" + "WWWW" + "WWWWWW" + "." + "WWWWW",
                "........C............C........",
                "..............E...............",
                "WWW.WWW" + ".." + "WWWWWDWWWWW" + ".." + "WWWW.WWW",
                "Q...QQ" + "W" + ".." + "W" + "M.M...M.M" + "W" + ".." + "W" + "o.o.o.o",
                "..X..." + "." + ".." + "W" + "....T...." + "W" + ".." + "W" + "...E...",
                "H....." + "W" + ".." + "W" + ".E......." + "W" + ".." + "." + "o.o.o.o",
                "Q.QQ.Q" + "W" + ".." + "W" + "M.M...M.M" + "W" + ".." + "W" + "......G",
                "WWWWWWW" + ".." + "WWWWWWWWWWW" + ".." + "WWWWWWWW",
                "..V.....F.......##.....C......",
                "......##..........S.....oo....",
                ".G..........C.........E.......",
                "P............................Z",
            },
            Rooms = new[]
            {
                "v 0,0 6,6 ARSENAL", "o 9,0 17,6 GABINETE DO COMANDO", "m 20,0 29,6 SALA DO RADAR",
                "e 0,11 5,14 GERADORES", "c 10,11 18,14 CENTRO DE VIGILÂNCIA", "b 23,11 29,14 CASERNA",
                "y 0,16 29,19 PERÍMETRO", "x 27,18 29,19 HELIPORTO"
            },
            Routes = new[] { "24,2 21,5 28,5 28,1", "11,3 15,5 10,5", "1,9 28,9", "26,12 23,12 23,14 28,14", "0,13 4,12 1,11", "11,13 17,13 17,12 11,12", "8,16 20,16 20,18 8,18", "18,17", "22,18 27,17 27,19 15,19" },
            Mission = new MissionDef
            {
                codename = "OLHO DE FALCÃO",
                briefing = "A Base Falcão coordena uma operação militar ilegal. Precisas do cartão do oficial de serviço, da rede de câmaras desligada e dos planos guardados no arsenal. O comandante não pode sair vivo.",
                objectives = new[]
                {
                    new ObjectiveDef("card", "Roubar o cartão do oficial de serviço", StealKeycard, tag: "F"),
                    new ObjectiveDef("surv", "Entrar no centro de vigilância", OpenDoor, tag: "surv"),
                    new ObjectiveDef("cams", "Desligar a rede de câmaras", DisableCameras),
                    new ObjectiveDef("cmddoor", "Entrar no gabinete do comando", OpenDoor, tag: "cmd"),
                    new ObjectiveDef("hack", "Aceder ao computador do comando", Hack, tag: "cmd", important: true),
                    new ObjectiveDef("intel", "Recuperar os planos de operação (arsenal)", CollectIntel, revealedBy: "hack", important: true),
                    new ObjectiveDef("commander", "Neutralizar o comandante", EliminateTarget, tag: "commander", important: true),
                    new ObjectiveDef("exit", "Fugir pelo heliporto", Extract),
                    new ObjectiveDef("power", "Sabotar os geradores (blackout)", Sabotage, optional: true, tag: "power"),
                    new ObjectiveDef("comms", "Cortar as comunicações do radar", Sabotage, optional: true, tag: "comms"),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[]
                {
                    new PropDef("T0", tag: "cmd", label: "COMPUTADOR DO COMANDO", effect: EffectType.OpenDoors, effectTarget: "armory"),
                    new PropDef("T1", tag: "surv", label: "CONSOLA DE VIGILÂNCIA", effect: EffectType.DisableCameras),
                    new PropDef("X0", tag: "comms", label: "RADAR", effect: EffectType.JamRadio),
                    new PropDef("X1", tag: "power", label: "GERADORES", effect: EffectType.Blackout),
                    new PropDef("D0", tag: "armory", label: "ARSENAL"),
                    new PropDef("D1", tag: "cmd", label: "GABINETE DO COMANDO", keycard: "F"),
                    new PropDef("D2", tag: "surv", label: "CENTRO DE VIGILÂNCIA", keycard: "F"),
                    new PropDef("I0", label: "PLANOS DE OPERAÇÃO"),
                    new PropDef("Z0", label: "HELIPORTO"),
                },
                guards = new[]
                {
                    new GuardRoleDef(1, targetTag: "commander", label: "COMANDANTE"),
                    new GuardRoleDef(6, keycard: "F", label: "OFICIAL DE SERVIÇO"),
                }
            }
        };

        // =====================================================================================
        // 10 · ABISMO — complexo subterrâneo: átrio dos elevadores → setor interior (laboratórios, segurança,
        //      reator) → núcleo → poço de emergência. Tudo depende do passo anterior.
        // =====================================================================================
        private static LevelData Abismo() => new LevelData
        {
            Name = "Abismo", Location = "Complexo subterrâneo Abismo · 40 m abaixo do solo", DefaultZone = "h", DefaultZoneName = "GALERIA SUBTERRÂNEA",
            Hint = "Cada porta depende da anterior. Planeia antes de avançar.",
            GuardViewDistance = 11f, GuardChaseSpeed = 5.3f, GuardConfirmTime = 0.12f, GuardReaction = 1.2f,
            CorpseInvestigation = true, RadioRange = 1.6f, CameraRange = 10.5f, CameraDetectTime = 0.7f,
            Map = new[]
            {
                "Z...." + "W" + "..." + "W" + "R.R.T..R.R" + "W" + "..." + "W" + "Q.X.Q",
                "....." + "W" + ".G." + "W" + ".....I...." + "W" + "..." + "W" + ".....",
                "....." + "W" + "..." + "W" + "R.R..E.R.R" + "W" + "..." + "W" + ".....",
                "....." + "W" + "..." + "W" + ".........." + "W" + "..." + "W" + "..E..",
                "WW.WW" + "W" + "..." + "W" + "R.R....R.R" + "W" + "..." + "W" + "WW.WW",
                "S........" + "W" + ".........." + "W" + ".........",
                "....C...." + "WWWWWDWWWWWW" + ".........",
                ".........................C....",
                "......E..............E........",
                "WWWW.WWWW" + ".." + "WWW..WWW" + ".." + "WWWW.WWWW",
                "L.L..L.L" + "W" + ".." + "W" + "M.MM.M" + "W" + ".." + "W" + "Q.Q..Q.Q",
                "........" + "W" + ".." + "W" + "..T..." + "W" + ".." + "W" + "........",
                "L.L..L.L" + "." + ".." + "." + "......" + "." + ".." + "." + "...X....",
                "...E...." + "W" + ".." + "W" + ".H...." + "W" + ".." + "W" + "..E.....",
                "L.L..L.L" + "W" + ".." + "W" + "M.MM.M" + "W" + ".." + "W" + "Q.Q..Q.G",
                "WWWWWWWWW" + ".." + "WWWWWWWW" + ".." + "WWWWWWWWW",
                ".........C..........C.........",
                "WWWWWWWWWWWWWW" + "D" + "WWWWWWWWWWWWWWW",
                "........." + "E" + "..........." + "W" + "M.M..M.M",
                "..oo.....##.....oo..." + "W" + "....T...",
                ".G..................C" + "." + "......F.",
                "...P..........................",
            },
            Rooms = new[]
            {
                "x 0,0 4,3 POÇO DE EMERGÊNCIA", "v 10,0 19,5 NÚCLEO ABISMO", "m 25,0 29,3 COMUNICAÇÕES",
                "l 0,10 7,14 LABORATÓRIOS", "c 12,10 17,14 SEGURANÇA INTERNA", "e 22,10 29,14 REATOR",
                "r 0,18 20,21 ÁTRIO DOS ELEVADORES", "c 22,18 29,21 POSTO DE CONTROLO"
            },
            Routes = new[]
            {
                "11,3 18,3 18,5 11,5", "27,3 25,1 29,1", "0,5 8,5", "1,8 13,8 13,7 1,7", "21,8 28,8 28,5 21,5",
                "3,13 1,11 6,11 6,13", "13,13 17,13 17,12 12,12", "24,13 23,11 28,11 28,13", "10,18 18,18", "28,20 23,20 25,18"
            },
            Mission = new MissionDef
            {
                codename = "ABISMO",
                briefing = "O Protocolo Abismo está no núcleo do complexo, 40 metros abaixo do solo. Abre caminho setor a setor: elevador, vigilância, cartão do chefe de segurança, núcleo — e sai pelo poço de emergência.",
                objectives = new[]
                {
                    new ObjectiveDef("lift", "Hackear o terminal do elevador", Hack, tag: "elevator"),
                    new ObjectiveDef("cams", "Desligar as câmaras do setor interior", DisableCameras, tag: "inner"),
                    new ObjectiveDef("card", "Obter o cartão do chefe de segurança", StealKeycard, tag: "C"),
                    new ObjectiveDef("door", "Abrir o núcleo", OpenDoor, tag: "core"),
                    new ObjectiveDef("hack", "Hackear o servidor do núcleo", Hack, tag: "core", important: true),
                    new ObjectiveDef("intel", "Recuperar o Protocolo Abismo", CollectIntel, revealedBy: "hack", important: true),
                    new ObjectiveDef("exit", "Fugir pelo poço de emergência", Extract),
                    new ObjectiveDef("power", "Desligar o reator auxiliar (blackout)", Sabotage, optional: true, tag: "power"),
                    new ObjectiveDef("comms", "Cortar as comunicações", Sabotage, optional: true, tag: "comms"),
                    new ObjectiveDef("all", "Eliminar todos os guardas", EliminateAll, optional: true),
                    new ObjectiveDef("gems", "Recolher os diamantes", CollectGems, optional: true),
                },
                props = new[]
                {
                    new PropDef("T0", tag: "core", label: "SERVIDOR DO NÚCLEO"),
                    new PropDef("T1", tag: "sec", label: "CONSOLA DE SEGURANÇA", effect: EffectType.DisableCameras, effectTarget: "inner"),
                    new PropDef("T2", tag: "elevator", label: "TERMINAL DO ELEVADOR", effect: EffectType.OpenDoors, effectTarget: "b2"),
                    new PropDef("C0", tag: "inner"), new PropDef("C1", tag: "inner"), new PropDef("C2", tag: "inner"), new PropDef("C3", tag: "inner"),
                    new PropDef("C4", tag: "hall"),
                    new PropDef("X0", tag: "comms", label: "COMUNICAÇÕES", effect: EffectType.JamRadio),
                    new PropDef("X1", tag: "power", label: "REATOR AUXILIAR", effect: EffectType.Blackout),
                    new PropDef("D0", tag: "core", label: "NÚCLEO", keycard: "C"),
                    new PropDef("D1", tag: "b2", label: "SETOR INTERIOR"),
                    new PropDef("I0", label: "PROTOCOLO ABISMO"),
                    new PropDef("Z0", label: "POÇO DE EMERGÊNCIA"),
                },
                guards = new[] { new GuardRoleDef(6, keycard: "C", label: "CHEFE DE SEGURANÇA") }
            }
        };
    }
}
