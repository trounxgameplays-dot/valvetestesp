# Project B — ESP em servidor de testes autorizado

## O que esta versão faz

A versão 0.13.0 usa uma camada externa de caixas 2D alimentada pelo servidor dedicado de teste.

O servidor CounterStrikeSharp envia um pacote separado que contém:
- a câmera de uma única pessoa humana, identificada pelo SteamID vindo do GSI local;
- bots vivos do time adversário;
- jogadores humanos vivos do time adversário somente quando três traços do servidor (cabeça, tronco e parte inferior do corpo) confirmam linha de visão até o próprio jogador;
- posição mundial, limites de colisão, nome, time e vida dos alvos aceitos.

O filtro de visibilidade roda no servidor antes de qualquer coordenada humana ser enviada ao overlay. Se um obstáculo bloquear qualquer uma das três amostras, o jogador humano não entra no pacote. Em mapas abertos, os jogadores adversários que estejam no campo de visão podem receber caixas normalmente. O HUD GSI continua separado e exibe os dados do jogador local.

O overlay projeta os oito cantos do volume de colisão na tela, usando a posição/orientação/FOV da câmera recebida do servidor. O servidor atualiza os alvos no intervalo configurado (padrão de 100 ms); a janela WPF redesenha a cada 33 ms.

## Limite de instalação desta primeira versão

O receptor Bot ESP escuta **somente em `127.0.0.1:5106`**. Portanto, para esta primeira entrega, o cliente Project B e o servidor dedicado com CounterStrikeSharp precisam estar na **mesma máquina Windows**.

O adaptador é um plugin de **servidor dedicado CounterStrikeSharp**. Ele não é instalado na pasta do executável cliente de CS2. Uma partida local hospedada apenas pelo cliente, sem um servidor CounterStrikeSharp, não fornece este canal de entidades.

Não altere o arquivo `gamestate_integration_logitech.cfg`. A integração GSI do Project B permanece na porta 5105; o feed Bot ESP é separado na porta 5106.

## Instalação — cinco etapas

### 1. Atualizar o overlay

1. Feche o Project B 0.12.0.
2. Baixe e abra `ProjectB-Overlay-0.13.0.exe`.
3. Confirme que a HUD mostra **GSI CONECTADO** e o nick correto.

O primeiro recebimento GSI identifica o SteamID do observador e cria automaticamente:

```text
%LOCALAPPDATA%\ProjectB\bot-esp-token.txt
%LOCALAPPDATA%\ProjectB\bot-esp-server-config.json
```

O segundo arquivo contém os cinco campos que precisam ser mesclados à configuração do servidor. O token é um segredo local; não o publique nem o envie a terceiros.

### 2. Abrir o arquivo de configuração gerado

Confirme que `bot-esp-server-config.json` existe em `%LOCALAPPDATA%\ProjectB`.

Ele contém:
- `enableBotEsp`
- `botEspObserverSteamId` — o SteamID do nick mostrado pela HUD;
- `botEspEndpoint` — `http://127.0.0.1:5106/`;
- `botEspToken` — token aleatório desta instalação;
- `botEspCaptureIntervalMs` — padrão de 100 ms.

### 3. Instalar o adaptador e mesclar a configuração

No ZIP, abra `scripts\Install-ProjectB-BotEsp.ps1`. Clique com o botão direito e execute com PowerShell, ou abra o script no PowerShell. Ele solicita elevação UAC e abre duas janelas:

1. Selecione a pasta `plugins` do CounterStrikeSharp no servidor dedicado:
   `<SERVIDOR-CS2>\game\csgo\addons\counterstrikesharp\plugins`.
2. Selecione o arquivo `ProjectBObserver.json` em `<SERVIDOR-CS2>\game\csgo\addons\counterstrikesharp\configs`. Caso o arquivo ainda não exista, selecione o nome `ProjectBObserver.json` na pasta `configs`; o script cria a configuração Bot ESP mínima.

O instalador copia `ProjectB.Cs2Adapter.dll` e `ProjectB.Contracts.dll` para `ProjectB.Cs2Adapter`, preserva os outros campos do JSON e cria um backup datado antes de alterar um arquivo existente. Não substitui bibliotecas do CounterStrikeSharp.

O arquivo `Merge-ProjectB-BotEspConfig.ps1` permanece no pacote como alternativa quando o plugin já foi copiado.

Se ainda não existir configuração, use `server-config/ProjectBObserver.BotEspOnly.example.json` como ponto de partida e preencha `serverId` e `matchId`.

Mantenha `allowLiveMatchTelemetry` como `false` para este modo de ESP local. Não é necessário habilitar o envio geral de snapshots humanos nem configurar a API para usar este feed local.

### 5. Reiniciar e testar com bots

1. Reinicie o servidor dedicado para carregar/recarregar o plugin.
2. Entre nesse servidor usando o mesmo SteamID e nick que aparecem na HUD.
3. Adicione bots adversários no servidor privado.
4. Com o Project B aberto e **GSI CONECTADO**, pressione `Ctrl+Shift+E` ou clique em **ESP**.
5. As caixas devem acompanhar os bots inimigos e os jogadores adversários cuja linha de visão tenha sido confirmada pelo servidor. Feche e reabra o overlay com o mesmo atalho.

Atalhos:
- `Ctrl+Shift+E`: mostrar/ocultar ESP;
- `Ctrl+Shift+O`: mostrar/ocultar HUD;
- `Ctrl+Shift+Q`: encerrar Project B.

## Diagnóstico

- **HUD GSI conectada, mas “Aguardando servidor de teste”:** o plugin não carregou, o servidor não está na mesma máquina, o token não foi mesclado ou a porta 5106 está ocupada.
- **Identidade do observador não corresponde:** confirme que o SteamID do GSI e `botEspObserverSteamId` são da mesma conta humana que entrou no servidor.
- **Nenhuma caixa:** confirme que há bots vivos no time oposto ao observador; bots do mesmo time são descartados.
- **Erro ao carregar plugin:** confira o log do CounterStrikeSharp e os três arquivos do adaptador na pasta do plugin.
- **Sem GSI:** confirme que o CS2 foi reiniciado depois que o overlay instalou `gamestate_integration_projectb.cfg`.

## Segurança e escopo

- O receiver do overlay faz bind apenas em loopback.
- O token do feed é aleatório e validado em comparação de tempo constante.
- A rota ESP aceita bots e jogadores adversários vivos; IDs de jogador humano são aceitos somente com `lineOfSightConfirmed=true` no contrato e após os três traços do servidor.
- O adaptador só adiciona bots ao array `EnemyBots`; jogadores humanos ficam em `VisibleEnemyPlayers` e só entram após confirmação de linha de visão pelo servidor.
- O observador humano é usado somente como câmera e identidade; seus dados não entram na lista de alvos.
- Não há leitura/escrita de memória do cliente, injeção de DLL, driver, captura de pacotes ou captura de tela.
- Esta primeira entrega não suporta servidor remoto. Um endpoint remoto exigiria um relay separado, autenticação e transporte protegido; não altere o bind local para `0.0.0.0`.

## Limite de validação

A CI valida a compilação do plugin, do contrato, do receiver e da janela WPF, além dos testes automatizados do contrato de alvos visíveis. A CI não inicia seu servidor CS2 nem pode provar que o plugin está carregado no seu host. A confirmação final é o teste com bots no servidor dedicado privado.
