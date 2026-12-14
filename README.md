# Project B — HUD e Bot ESP

**Overlay 0.13.0** · Windows x64 · .NET 10 · WPF

O Project B tem duas fontes separadas:
- **HUD local:** Game State Integration (GSI), com nick, mapa, rodada, vida, armadura, dinheiro, estatísticas e arma do jogador atualmente identificado.
- **Bot ESP:** feed separado de um servidor dedicado CounterStrikeSharp privado, limitado a bots inimigos vivos do observador configurado. O feed não recebe posições de outros jogadores humanos.

O overlay é externo e transparente. O projeto não lê nem escreve a memória do processo cliente e não injeta módulos no jogo.

## Download

- `ProjectB-Overlay-0.13.0.exe`: executável autocontido Windows x64.
- `ProjectB-Overlay-Package-0.13.0.zip`: executável, plugin CounterStrikeSharp, script de mesclagem e tutorial Bot ESP.

## HUD GSI

1. Abra o executável.
2. Na primeira execução, o Project B cria seu token GSI e instala um arquivo próprio `gamestate_integration_projectb.cfg` no CS2. O arquivo Logitech existente permanece intacto.
3. Reinicie o CS2 e confirme **GSI CONECTADO**.

Atalhos: `Ctrl+Shift+O` oculta/mostra a HUD; `Ctrl+Shift+E` oculta/mostra o Bot ESP; `Ctrl+Shift+Q` encerra o programa.

## Bot ESP

O Bot ESP exige um servidor dedicado de teste com CounterStrikeSharp. O servidor e o overlay devem estar na mesma máquina nesta primeira versão, pois o receptor usa `127.0.0.1:5106`.

O overlay gera automaticamente o arquivo local `%LOCALAPPDATA%\ProjectB\bot-esp-server-config.json` depois de identificar o SteamID do observador por GSI. O ZIP contém o plugin e o instalador guiado `scripts\Install-ProjectB-BotEsp.ps1`, que copia o plugin para o diretório CounterStrikeSharp selecionado e mescla os cinco campos Bot ESP no JSON do servidor, preservando os demais dados e criando backup.

O adaptador só transmite entidades com `controller.IsBot == true`, vivas e no time adversário ao observador humano configurado. O overlay desenha caixas a partir dos volumes de colisão do servidor e da câmera do observador. Não há consulta a inimigos humanos.

Leia `BOT-ESP-SETUP.md` para os cinco passos completos, pré-requisitos, configuração e diagnóstico.

## Validação

A compilação e os testes automatizados são executados no Windows GitHub Actions. Eles validam o contrato bot-only e o código compilado; não iniciam seu servidor de teste. A confirmação final precisa ser feita no servidor dedicado local com bots.
