# Lâmina Silenciosa — Máquinas de Estados em Unity

Jogo **stealth top-down** (inspirado em *Hunter Assassin*, com arte própria) feito em Unity 6.3 (URP).
És um assassino com uma faca, num armazém às escuras: tens de eliminar todos os guardas sem seres apanhado
pelas lanternas deles. O **Player**, os **Guardas (NPCs)** e o **fluxo do jogo** são máquinas de estados (FSM),
todas com o **mesmo motor feito de raiz** (`StateMachine.cs`, sem bibliotecas externas).

---

## 1. Como jogar

1. Abrir o projeto `aula2011` no Unity (6000.3.24f1) e carregar em **Play** (funciona em qualquer cena).
2. No menu, escolher o nível e carregar em **JOGAR**.

| Controlo | Ação |
|---|---|
| **Clique esquerdo** no chão (ou manter e arrastar) | Mover — anel no destino + linha fina do percurso (âmbar = interrompido, cruz = inacessível) |
| **Clique num guarda** | Persegue-o tentando chegar **por trás** dele |
| **Clique num objeto** (terminal, câmara, porta, equipamento, documentos) | Vai até ele e interage (fica parado e vulnerável; clicar no chão abandona) |
| **ESPAÇO** (ou clique no painel) durante o hacking | Tranca um nó quando o cursor está no sinal |
| Chegar perto de um guarda (frente, lado ou costas) | Ataque automático |
| P / Esc | Pausa |
| F1 | Painel das máquinas de estados |
| Menus: ↑/↓ + Enter, ←/→ ajustar, Tab separador, Esc voltar | Navegação por teclado (o rato também funciona) |

**Não há habilidades de fuga** (o Dash foi removido): a sobrevivência depende do posicionamento e do stealth.

### Regras de stealth
- **Pela frente, pelo lado ou por trás:** a direção do guarda não é requisito para o eliminar.
- **Pelas costas** (≥ 115°) = eliminação instantânea. **Pela frente/lado** = dano da faca (elimina os guardas normais; o pesado aguenta).
- Guardas em **Alerta/Combate** só podem ser eliminados mais de perto (alcance × 0,7).
- Não se pode atacar através de caixas/paredes — incluindo as **caixas baixas** (a linha é testada ao peito e rente ao chão).
  Tudo é **revalidado no momento do golpe**: se o guarda se afastar ou ficar tapado a tempo → **FALHOU!**
- A **deteção é progressiva**: o medidor por cima do guarda enche enquanto te vê (mais depressa ao perto e se ele já estiver alerta).
- **Cadáveres** ficam no chão: se um guarda encontrar um, investiga, avisa os colegas por rádio e o **alerta da zona** sobe.
- Ser detetado é perigoso: os guardas disparam ~3 tiros/s e 4 tiros matam.

### Campanha: 10 operações
Cada nível é uma **operação** com localização, briefing, objetivos obrigatórios e opcionais, e um mapa desenhado
à volta da missão (sala de servidores para o hacking, centro de segurança para as câmaras, arquivo para documentos,
sala elétrica para a sabotagem, saída de emergência para a fuga). O HUD mostra a sala onde estás.

| # | Fase | Operação | Local | Objetivos (→ = desbloqueia o seguinte) |
|---|---|---|---|---|
| 1 | Introdução | PRIMEIRO CORTE | Armazém 7 | eliminar 2 guardas · (opc.) guia de transporte, diamantes |
| 2 | Introdução | MARÉ BAIXA | Terminal de contentores | manifesto no escritório portuário → revela a rampa · fugir · (opc.) eliminar todos, diamantes |
| 3 | Aprendizagem | COFRE | Arquivo subterrâneo | cartão (guarda) → cofre → ficheiros · fugir · (opc.) terminal que localiza o cartão, guarda do cofre |
| 4 | Aprendizagem | BLACKOUT | Fábrica Kessler | gerador na sala elétrica (desliga as câmaras) · cartão no escritório → saída de serviço · fugir |
| 5 | Intermédio | SILENT BREACH | Posto de comando militar | 2 câmaras · computador central (sala de servidores) → abre o arquivo e revela os ficheiros · fugir |
| 6 | Intermédio | CONSELHO SOMBRA | Sede Halvorsen Corp | entrar pela garagem · cartão do diretor → gabinete do CEO → computador → arquivo → contratos · heliporto |
| 7 | Avançado | PROJETO HÉLIX | Laboratório Biogenix | cartão nos balneários → contenção → amostra · destruir o servidor (faz barulho) · saída de emergência |
| 8 | Avançado | NÓ ZERO | Centro de dados Aurora | cortar a energia · núcleo (cartão do administrador **ou** centro de operações) → servidor → disco · telhado |
| 9 | Especialista | OLHO DE FALCÃO | Base de vigilância | cartão do oficial → centro de vigilância (5 câmaras) · gabinete → computador → arsenal · comandante · heliporto |
| 10 | Especialista | ABISMO | Complexo subterrâneo | elevador → setor interior · câmaras · cartão do chefe → núcleo → servidor → protocolo · poço de emergência |

**Dificuldade** — sobe pela arquitetura e pela inteligência dos guardas, não pelo dano:
mapas de 16×13 a 30×22 células; 2 → 10 guardas; 0 → 5 câmaras (mais rápidas e com mais alcance);
reação dos guardas ×0,8 → ×1,2; visão 7,5 → 11 m; rádio ×0,8 → ×1,6; os guardas só investigam cadáveres a partir do nível 5.

Mecânicas: **terminais** com minijogo de intrusão (erro = ruído), **câmaras** com campo de visão e alarme por rádio,
**cartões de acesso** e **portas de segurança** (bloqueiam o NavMesh até abrirem), **sabotagem** (blackout, rádio cortado,
ruído que atrai guardas), **documentos**, **zonas** a alcançar e **saída** que só abre com os obrigatórios feitos.
Os níveis são ScriptableObjects editáveis no Inspector: `Assets/FSM/Resources/Levels/OP01_Armazem.asset` … `OP10_Abismo.asset`
(predefinidos em `Game/CampaignLibrary.cs`; menu **VEIL > Campanha > Repor níveis predefinidos**).
### Classificação de cada nível
Concluir exige os objetivos **obrigatórios**. As estrelas premiam o resto:
★ missão cumprida · ★ todos os opcionais (inclui diamantes) · ★ nunca detetado (câmaras incluídas).
Nota **S** = 3 estrelas e nenhuma eliminação ruidosa.

### Personagem 3D e animações
O operacional (≈7,5 mil triângulos, 22 ossos com nomes Mixamo, 11 materiais URP) e as 24 animações são gerados pelo
**Blender em modo background** a partir de `Tools/Blender/veil_character.py` (menu *VEIL > Personagem > Gerar
personagem e animações com o Blender*, ou `blender -b --factory-startup --python Tools/Blender/veil_character.py -- Assets/VEIL/Character`).
Os ciclos de marcha são construídos com os pés **presos ao chão** (IK de duas articulações por frame: o ponto de apoio
recua exatamente à velocidade do ciclo) e o `VEIL_rig.json` diz ao Unity a velocidade nativa de cada ciclo
(correr e correr agachado a 6,5 m/s = velocidade real do jogador → pés sem deslizar).

O importador (`VeilCharacterImporter`) configura o Humanoid e gera o Animator Controller:
- **Base**: Blend Tree 2D de locomoção (Idle ↔ postura de combate por `Alert`, rodar no sítio, andar, correr),
  Blend Tree furtiva (agachado parado / a andar / corrida furtiva), arrancar/parar, variações de Idle (olhar à volta,
  ajustar a postura), eliminações frente/costas, 4 interações, reação a tiro e morte; IK de cabeça (olha para os guardas
  e para o objeto com que interage) e Foot IK nos estados de locomoção;
- **Inclinacao** (aditiva): inclina o corpo para dentro das curvas.

`PlayerAnimator` só observa: mede a velocidade real, pára a animação logo que o jogador pára, suaviza as viragens do
corpo visível (o jogador continua a rodar à velocidade de jogo) e escolhe a postura (furtiva perto de guardas
desprevenidos, combate quando há perigo). Pode trocar-se qualquer animação por uma do Mixamo com o mesmo nome
(ver `Assets/VEIL/Character/LEIA-ME.txt`). Sem o prefab `Resources/VEIL_PlayerCharacter`, volta a personagem procedimental.

### Diamantes
Lapidação brilhante redonda gerada por código (`Visuals/GemVisual.cs`: 57 facetas + rondízio, 110 triângulos, cada faceta
com a sua normal) e shader de cristal `Resources/Shaders/VEIL_Gem.shader` (refração com dispersão através da cópia
opaca do URP, reflexos, "fogo" por faceta, cintilação da luz principal; sem cópia opaca — qualidade Mobile — usa
reflexos e cor própria). Flutuam e rodam devagar, têm um halo discreto no chão e brilhos ocasionais; quando o jogador
se aproxima sobem e brilham mais, e ao serem apanhados voam para o jogador e desfazem-se num anel de luz.
A recolha (raio 1,2 m, contagem, objetivos) continua em `Game/Crystal.cs`, sem colisores.

---

## 2. Arquitetura

```
Assets/FSM/
├── Core/StateMachine.cs        ← IState, State<TOwner>, StateMachine (o motor da FSM)
├── Player/PlayerController.cs  ← input do rato, caminho (NavMesh), escolha do alvo e FSM do jogador
├── Player/PlayerStates.cs      ← Parado, Andar, Atacar, Ferido, Morto
├── Enemy/EnemyAI.cs            ← perceção progressiva, níveis de alerta, cadáveres, vulnerabilidade + FSM do guarda
├── Enemy/EnemyStates.cs        ← Patrulhar, Suspeito, Investigar Corpo, Procurar, Recuar, Perseguir, Disparar, Morto
├── Enemy/GuardTypes.cs         ← enum GuardType + GuardProfile (atributos de cada tipo)
├── Enemy/GuardTypeSettings.cs  ← asset FSM_GuardTypes (editável no Inspector)
├── Enemy/GuardSquad.cs         ← "rádio": alerta da zona, cadáveres descobertos, procura coordenada
├── Enemy/Bullet.cs             ← balas dos guardas
├── Enemy/VisionConeVisual.cs   ← lanterna/cone de visão com a cor do estado
├── Game/GameManager.cs         ← FSM do jogo: Menu, Preparar, A Jogar, Pausa, Vitória, Game Over
├── Game/LevelRating.cs         ← estrelas, nota e pontuação
├── Game/Levels.cs              ← os 5 níveis (mapas em texto + percursos) e progresso guardado
├── Game/MenuUI.cs              ← todos os ecrãs: menu principal, seleção de níveis, definições, briefing, pausa, vitória, derrota
├── Game/DebugHUD.cs            ← HUD em jogo, medidores de deteção, painel das FSM (F1)
├── Game/GameSettings.cs        ← definições guardadas: volumes, resolução, modo de ecrã, qualidade, VSync
├── Game/DemoBootstrap.cs       ← constrói o nível a partir do mapa
├── UI/VeilUI.cs                ← identidade visual: paleta, tipografia, texturas e ícones gerados por código
├── UI/VeilWidgets.cs           ← botões, separadores, sliders, seletores + navegação por teclado
├── Mission/                    ← missões: MissionTypes/Library/Settings (dados), MissionManager (estado),
│                                  Interactable + HackTerminal, SecurityCamera, SecurityDoor, Keycard,
│                                  SabotageTarget, IntelItem, ExtractionZone, MissionHUD (interface)
├── Player/PlayerAnimator.cs    ← liga a FSM/velocidade real ao Animator do modelo 3D (CharacterRigInfo)
├── Editor/VeilCharacterImporter.cs ← importa a personagem (Blender/Mixamo) e gera Animator Controller + prefab
├── Visuals/GemVisual.cs        ← diamante lapidado, animações e efeito de recolha (shader Resources/Shaders/VEIL_Gem)
│   (fora de Assets) Tools/Blender/veil_character.py ← gerador headless do modelo 3D e das animações
├── Visuals/PathVisual.cs, MeshUtil.cs ← indicador de movimento (anéis/linha planos)
├── Visuals/Music.cs            ← música ambiente procedimental
├── Visuals/…                   ← texturas, contornos, sangue, sons, personagens
└── QA/VeilQA*.cs, Editor/QABuild.cs ← validação automática (só em builds de desenvolvimento, argumento -veilqa)
```

### O motor (`StateMachine.cs`)
- **`IState`**: `Enter()`, `Tick()`, `Exit()`.
- **`AddTransition(de, para, condição, motivo)`** e **`AddAnyTransition(para, condição, motivo)`**.
- **`Tick()`** procura a primeira transição verdadeira → `SetState()` (Exit do antigo → Enter do novo).

---

## 3. Diagramas de estados

### Player
```mermaid
stateDiagram-v2
    [*] --> Parado
    Parado --> Andar: clicou no chão
    Andar --> Parado: chegou ao destino
    Parado --> Atacar: guarda vulnerável ao alcance
    Andar --> Atacar: guarda vulnerável ao alcance
    Atacar --> Parado: golpe terminou
    Parado --> Interagir: chegou ao objeto
    Andar --> Interagir: chegou ao objeto
    Interagir --> Andar: abandonou (clicou no chão)
    Interagir --> Parado: interação terminou
    Ferido --> Parado: recuperou
    state "QUALQUER estado" as Any
    Any --> Ferido: levou um tiro
    Any --> Morto: vida = 0
```

### Guarda — níveis de alerta
| Nível | Estados | Comportamento |
|---|---|---|
| **Normal** | Patrulhar | percurso desenhado no nível (ciclo ou vai-e-volta); depois de um alerta fica *atento* |
| **Suspeito** | Suspeito | pára, olha (tempo de reação), vai ver o local devagar, olha à volta |
| **Alerta** | Procurar, Investigar Corpo, Recuar | procura coordenada com os colegas; investiga cadáveres; testemunha pede reforços |
| **Combate** | Perseguir, Disparar | sistema de combate (inalterado) |

```mermaid
stateDiagram-v2
    [*] --> Patrulhar
    Patrulhar --> Suspeito: viu/ouviu algo estranho
    Patrulhar --> InvestigarCorpo: encontrou um cadáver
    Patrulhar --> Procurar: alerta por rádio
    Patrulhar --> Recuar: viu um colega morrer
    Suspeito --> Patrulhar: não encontrou nada
    InvestigarCorpo --> Procurar: cadáver → procurar o assassino
    Recuar --> Procurar: acalmou-se
    Procurar --> Patrulhar: desistiu (fica atento)
    Patrulhar --> Perseguir: detetou o jogador
    Suspeito --> Perseguir: confirmou o jogador
    Procurar --> Perseguir: encontrou o jogador
    Perseguir --> Disparar: jogador na mira
    Disparar --> Perseguir: disparou
    Perseguir --> Procurar: perdeu o contacto visual
    state "QUALQUER estado" as Any
    Any --> Perseguir: foi atacado
    Any --> Morto: foi eliminado
```

### Tipos de guarda (asset `Assets/FSM/Resources/FSM_GuardTypes` — editável no Inspector)
| Tipo | Vida | Velocidade | Visão | Reação | Extra |
|---|---|---|---|---|---|
| Normal | 100 | ×1 | ×1, 90° | ×1 | — |
| Pesado | 220 | ×0,75 | ×0,95, 80° | ×0,85 | aguenta golpes pelo lado; maior, ombreiras |
| Atirador | 90 | ×0,9 | ×1,35, 60° | ×1 | +4 m de alcance, antecipa o movimento; espingarda |
| Rápido | 70 | ×1,35 | ×0,9, 100° | ×1,4 | ouve mais longe; mais pequeno, boné |

### Jogo
```mermaid
stateDiagram-v2
    [*] --> Menu
    Menu --> Preparar: JOGAR
    Preparar --> AJogar: 1.8 s
    AJogar --> Pausa: P/Esc
    Pausa --> AJogar: P/Esc
    AJogar --> Vitoria: todos os alvos eliminados
    AJogar --> GameOver: jogador morreu
```

---

## 4. Níveis
Legenda dos mapas (`Levels.cs`): estrutura `.` chão · `W` parede · `Y` pilar; cobertura `#` caixa alta · `B` empilhadas ·
`o` caixas baixas (não tapam a visão) · `U` prateleiras · `N` contentor · `V` veículo; mobiliário `R` servidores ·
`A` armários · `Q` quadro elétrico · `J` secretária · `M` consola · `L` bancada (estes três são baixos);
jogo `P` jogador · `G` diamante · `E H S F` guardas; missão `T C D K X I Z`.
`Rooms` define as salas (zona, retângulo, nome): pavimento, luz e nome no HUD. Cada guarda tem um percurso em `Routes`.

---
## 5. Vídeos

**Vídeo 1 (jogo, F1 ligado):** menu → nível 1 → eliminar por trás (*SILENCIOSO!*) → eliminar pela frente (o guarda vê-te, mas a faca chega) →
deixar um corpo à vista → outro guarda *Investigar Corpo* → *Procurar* com o alerta da zona a subir →
ser detetado (*Perseguir/Disparar*) → esconder-se → *Procurar* → *Patrulhar (atento)* → resumo com nota e estrelas.

**Vídeo 2 (código):**
1. `StateMachine.cs` — o motor.
2. `PlayerController.BuildStateMachine()` e `FindAttackTarget()`.
3. `EnemyAI.BuildStateMachine()` — as transições por nível de alerta (a ordem é a prioridade).
4. `EnemyAI.UpdatePerception()` — deteção progressiva; `CanBeAssassinatedBy()` — regras de stealth.
5. `EnemyStates.cs` — `EnemySuspiciousState`, `EnemyInvestigateCorpseState`, `EnemySearchState`.
6. `GuardSquad.cs` — coordenação por rádio e alerta da zona.
7. `GameManager.cs` + `LevelRating.cs` — o mesmo motor no fluxo do jogo e a classificação.
