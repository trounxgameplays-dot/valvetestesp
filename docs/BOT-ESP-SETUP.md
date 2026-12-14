# Project B — ESP BOT em servidor de testes autorizado

## O que esta versão faz

A versão 0.13.0 substitui o painel sintético anterior por uma camada externa de caixas 2D alimentada pelo servidor dedicado de teste.

O servidor CounterStrikeSharp envia um pacote separado que contém:
- a câmera de uma única pessoa humana, identificada pelo SteamID vindo do GSI local;
- somente bots vivos do time adversário;
- posição mundial e limites de colisão dos bots;
- nome, time e vida dos bots.

**A lista de alvos é bot-only.** O adaptador verifica `controller.IsBot == true` antes de criar cada alvo, exclui o time do observador e não envia coordenadas de outros jogadores humanos nessa rota. A HUD GSI continua separada e continua exibindo o nick do jogador local.

O overlay projeta os oito cantos do volume de colisão de cada bot na tela, usando a posição/orientação/FOV da câmera recebida do servidor. Como não é feito teste de visibilidade/oclusão, a caixa de um bot do servidor pode continuar visível quando existe uma parede entre ele e a câmera.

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

### 3. Instalar o adaptador no servidor dedicado local

Extraia o ZIP e copie os arquivos da pasta `server-plugin` para a pasta do plugin CounterStrikeSharp:

```text
<SERVIDOR-CS2>\game\csgo\addons\counterstrikesharp\plugins\ProjectB.Cs2Adapter\
```

Mantenha juntos, no mínimo:
- `ProjectB.Cs2Adapter.dll`
- `ProjectB.Contracts.dll`
- `ProjectB.Cs2Adapter.deps.json` (quando presente no pacote)

Não substitua as bibliotecas do próprio CounterStrikeSharp.

### 4. Mesclar a configuração BOT ESP no servidor

O arquivo ativo costuma estar em:

```text
<SERVIDOR-CS2>\game\csgo\addons\counterstrikesharp\configs\ProjectBObserver.json
```

No ZIP existe o script `Merge-ProjectB-BotEspConfig.ps1`. Execute-o no mesmo Windows que hospeda o servidor e selecione o `ProjectBObserver.json` do servidor dedicado.

O script:
- lê o arquivo de configuração gerado pelo overlay;
- cria uma cópia de segurança do JSON do servidor;
- mescla somente os cinco campos Bot ESP;
- preserva os demais campos, segredos, mapas e calibrações existentes.

Se ainda não existir configuração, use `server-config/ProjectBObserver.BotEspOnly.example.json` como ponto de partida e preencha `serverId` e `matchId`.

Mantenha `allowLiveMatchTelemetry` como `false` para este modo bot-only. Não é necessário habilitar o envio geral de snapshots humanos nem configurar a API para usar este feed local.

### 5. Reiniciar e testar com bots

1. Reinicie o servidor dedicado para carregar/recarregar o plugin.
2. Entre nesse servidor usando o mesmo SteamID e nick que aparecem na HUD.
3. Adicione bots adversários no servidor privado.
4. Com o Project B aberto e **GSI CONECTADO**, pressione `Ctrl+Shift+E` ou clique em **ESP BOT**.
5. As caixas devem acompanhar os bots inimigos vivos. Feche e reabra o overlay com o mesmo atalho.

Atalhos:
- `Ctrl+Shift+E`: mostrar/ocultar ESP BOT;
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
- A rota Bot ESP aceita apenas snapshots com IDs `bot-slot:`, time adversário e entidades vivas.
- O adaptador só adiciona ao array `EnemyBots` controladores identificados pelo servidor como bots.
- O observador humano é usado somente como câmera e identidade; seus dados não entram na lista de alvos.
- Não há leitura/escrita de memória do cliente, injeção de DLL, driver, captura de pacotes ou captura de tela.
- Esta primeira entrega não suporta servidor remoto. Um endpoint remoto exigiria um relay separado, autenticação e transporte protegido; não altere o bind local para `0.0.0.0`.

## Limite de validação

A CI valida a compilação do plugin, do contrato, do receiver e da janela WPF, além dos testes automatizados do contrato bot-only. A CI não inicia seu servidor CS2 nem pode provar que o plugin está carregado no seu host. A confirmação final é o teste com bots no servidor dedicado privado.
