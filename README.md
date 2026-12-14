# Project B — HUD e ESP

**Overlay 0.13.0** · Windows x64 · .NET 10 · WPF

O Project B mantém canais separados:

- **HUD local:** Game State Integration (GSI), com nick, mapa, rodada, vida, armadura, dinheiro, estatísticas e arma do jogador atualmente identificado.
- **ESP local:** feed de um servidor dedicado CounterStrikeSharp privado. Inclui bots adversários vivos e jogadores humanos adversários vivos somente quando três traces executados pelo servidor confirmam linha de visão até o próprio jogador (cabeça, tronco e parte inferior do corpo). Alvos humanos ocluídos não têm suas coordenadas enviadas ao overlay.

O overlay é externo e transparente. O projeto não lê nem escreve a memória do processo cliente e não injeta módulos no jogo.

## Download

- `ProjectB-Overlay-0.13.0.exe`: executável autocontido Windows x64.
- `ProjectB-Overlay-Package-0.13.0.zip`: executável, plugin CounterStrikeSharp, scripts de instalação/diagnóstico e documentação.

## HUD GSI

1. Abra o executável.
2. Na primeira execução, o Project B cria seu token GSI e instala um arquivo próprio `gamestate_integration_projectb.cfg` no CS2. O arquivo Logitech existente permanece intacto.
3. Reinicie o CS2 e confirme **GSI CONECTADO**.

Atalhos: `Ctrl+Shift+O` oculta/mostra a HUD; `Ctrl+Shift+E` oculta/mostra o ESP; `Ctrl+Shift+Q` encerra o programa.

## ESP local

O feed visual exige um servidor dedicado de teste com CounterStrikeSharp. O servidor e o overlay devem estar na mesma máquina nesta primeira versão, pois o receptor usa `127.0.0.1:5106`.

O overlay gera automaticamente o arquivo local `%LOCALAPPDATA%\ProjectB\bot-esp-server-config.json` depois de identificar o SteamID do observador por GSI. O ZIP contém o plugin e o instalador guiado `scripts\Install-ProjectB-BotEsp.ps1`, que copia o plugin para o diretório CounterStrikeSharp selecionado e mescla os cinco campos do feed no JSON do servidor, preservando os demais dados e criando backup.

O adaptador separa os alvos em dois grupos: bots vivos no time adversário e jogadores humanos vivos no time adversário cuja linha de visão tenha sido confirmada pelos três traces server-side. O contrato mantém os humanos em `VisibleEnemyPlayers`, com `LineOfSightConfirmed=true`; alvos bloqueados por parede ou outro obstáculo são omitidos. O overlay projeta os volumes de colisão a partir da câmera e do FOV do observador.

A telemetria administrativa geral é um canal separado; não é necessária para o feed visual local.

Leia `BOT-ESP-SETUP.md` para os cinco passos completos, pré-requisitos, configuração e diagnóstico.

## Validação

A compilação e os testes automatizados são executados no Windows GitHub Actions. Eles validam o contrato, a rejeição de alvos humanos sem confirmação de linha de visão e o código compilado; não iniciam seu servidor CS2 nem exercitam os traces no motor em uma partida real. A confirmação final precisa ser feita em servidor dedicado privado com bots e participantes que aceitaram o teste.
