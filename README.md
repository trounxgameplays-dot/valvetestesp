# Project B — HUD e ESP

**Overlay 0.14.0** · Windows x64 · .NET 10 · WPF

O Project B mantém dois canais independentes:

- **HUD local:** Game State Integration (GSI) em `127.0.0.1:5105`, com nick, mapa, rodada, vida, armadura, dinheiro, estatísticas e arma do jogador.
- **Feed ESP:** plugin CounterStrikeSharp no servidor dedicado envia snapshots autenticados ao overlay pela porta TCP 5106. Bots e jogadores humanos adversários só entram no feed quando três traces server-side confirmam linha de visão até o próprio alvo. Alvos ocluídos são omitidos.

O overlay é externo e transparente. Não lê nem escreve a memória do processo cliente, não injeta módulos e não instala drivers.

## Distribuição

- `ProjectB-Overlay-0.14.0.exe`: executável autocontido Windows x64.
- `ProjectB-Overlay-Package-0.14.0.zip`: executável, plugin CounterStrikeSharp, scripts de instalação/diagnóstico e documentação.

## HUD GSI

1. Abra o executável.
2. Na primeira execução, o Project B cria seu token GSI e instala `gamestate_integration_projectb.cfg` no CS2. O arquivo Logitech existente permanece intacto.
3. Reinicie o CS2 e confirme **GSI CONECTADO**.

Atalhos: `Ctrl+Shift+O` mostra/oculta a janela principal; `Ctrl+Shift+E` mostra/oculta o ESP; `Ctrl+Shift+Q` encerra o programa.

## Conexão do servidor

A janela principal permite selecionar:

- **Este computador (local):** servidor dedicado e overlay na mesma máquina; receiver em `127.0.0.1:5106`.
- **Servidor remoto (LAN privada / VPN):** informa o IP do servidor dedicado como origem permitida e o IP deste computador (overlay) como destino. O receiver vincula-se somente ao IP do overlay e aceita conexões apenas do IP do servidor.

O modo remoto usa HTTP com bearer token, sem TLS próprio. Use uma VPN privada criptografada ou uma rede de laboratório isolada. Nunca use IP público, redirecionamento de porta no roteador ou exposição à internet. A porta TCP 5106 é o feed do Project B; não é a porta de jogo do CS2.

O botão **Abrir config** abre `%LOCALAPPDATA%\ProjectB`, onde o overlay grava `bot-esp-server-config.json`. Esse arquivo contém um token secreto. Transfira-o ao computador do servidor apenas por um canal seguro.

## Instalação no servidor dedicado

O adaptador é um plugin de servidor. Uma partida local comum com bots, sem CounterStrikeSharp no host, não fornece esse feed.

1. Instale CounterStrikeSharp em um servidor dedicado CS2 autorizado.
2. Extraia o ZIP completo no computador do servidor, preservando `server-plugin` e `scripts`.
3. Execute `scripts\Install-ProjectB-BotEsp.ps1` como administrador.
4. Selecione o JSON gerado pelo overlay, a pasta `plugins` do CounterStrikeSharp e `ProjectBObserver.json` em `configs`.
5. Reinicie o servidor.

O instalador copia as duas DLLs do Project B, mescla os campos necessários e cria um backup datado da configuração anterior. Consulte `docs/BOT-ESP-SETUP.md` para o procedimento completo e a regra de firewall restrita ao IP do servidor.

## Validação

A compilação e os smoke tests são executados no Windows GitHub Actions. Eles validam o contrato, a rejeição de alvos sem confirmação de linha de visão, os endereços privados/VPN e o código compilado. A CI não inicia seu servidor CS2 nem exercita a sessão real; o aceite final exige um teste no servidor dedicado.
