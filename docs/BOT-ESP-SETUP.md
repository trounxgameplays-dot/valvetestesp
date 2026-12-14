# Project B — instalação e conexão do ESP de teste

## O que a versão 0.14.0 faz

O Project B possui dois canais independentes:

- **HUD local:** recebe Game State Integration (GSI) do CS2 em `127.0.0.1:5105`, com identidade, mapa, rodada, vida, armadura, dinheiro, estatísticas e arma.
- **Feed ESP:** um plugin CounterStrikeSharp no servidor dedicado envia snapshots autenticados ao overlay pela porta TCP 5106.

O adaptador server-side envia bots adversários vivos e jogadores humanos adversários vivos somente depois que três traces (cabeça, tronco e parte inferior do corpo) confirmam linha de visão até o próprio alvo. Os alvos humanos ficam em `VisibleEnemyPlayers`; bots em `EnemyBots`. O contrato rejeita alvos sem `LineOfSightConfirmed=true`.

O overlay é externo. Não lê nem escreve memória do cliente, não injeta DLL e não instala driver.

## Antes de começar

É necessário ter um **servidor dedicado CS2 com CounterStrikeSharp instalado**. O adaptador Project B é um plugin do servidor; ele não é instalado na pasta do CS2 cliente.

Uma partida local comum, criada pelo botão de prática com bots no cliente, não é suficiente por si só. O feed aparece quando o servidor que hospeda a sessão está executando o plugin CounterStrikeSharp.

A porta do feed é **TCP 5106**. Ela não é a porta de jogo do CS2 (por exemplo, 27015).

## Escolha o modo de rede

O overlay oferece dois modos no cartão **Conexão do servidor**.

### Modo local — servidor e overlay no mesmo computador

1. Selecione **Este computador (local)**.
2. Clique em **Aplicar rede**.
3. O receiver escuta em `127.0.0.1:5106`.
4. O arquivo gerado para o servidor usa `http://127.0.0.1:5106/`.

Neste modo, o servidor dedicado e o overlay precisam estar na mesma máquina Windows.

### Modo remoto — computadores diferentes

Use este modo somente por uma VPN privada criptografada (por exemplo, WireGuard/Tailscale) ou em uma rede de laboratório isolada e controlada. O feed usa HTTP com token bearer, sem TLS próprio. **Não use IP público, não encaminhe a porta no roteador e não exponha o receiver à internet.**

Você precisa dos dois IPv4 abaixo:

- **IP do servidor dedicado:** IP de origem do computador do servidor, visto pelo PC onde o overlay está rodando. Em uma VPN, use o IP da interface VPN do servidor.
- **IP deste PC (overlay):** IP da interface do computador onde o overlay está aberto. Em uma VPN, use o IP da interface VPN deste computador.

No Windows, consulte os endereços com:

```powershell
ipconfig
```

No overlay:

1. Selecione **Servidor remoto (LAN privada / VPN)**.
2. Preencha o IP do servidor dedicado.
3. Preencha o IP deste PC (overlay).
4. Clique em **Aplicar rede**.
5. Confirme que o status informa o receiver ativo no IP do overlay e a origem permitida do servidor.

O receiver vincula-se somente ao IP informado do overlay e rejeita qualquer origem diferente do IP do servidor cadastrado. O endpoint gerado no JSON aponta para o **IP do overlay**, porque é o servidor dedicado que envia o feed para o computador do overlay.

## Localizar e transferir o arquivo de configuração

Depois que o overlay receber o GSI e identificar o jogador local, ele gera:

```text
%LOCALAPPDATA%\ProjectB\bot-esp-token.txt
%LOCALAPPDATA%\ProjectB\bot-esp-network-settings.json
%LOCALAPPDATA%\ProjectB\bot-esp-server-config.json
```

Clique em **Abrir config** no overlay. O arquivo importante para o servidor é `bot-esp-server-config.json`.

Ele contém o SteamID do observador, endpoint, intervalo e um token aleatório. **O token é uma credencial. Não o cole em chat, não o envie por e-mail sem proteção e não o publique no GitHub.**

Se o servidor estiver em outro computador, transfira esse JSON por um canal seguro dentro da VPN. Não altere o token e não copie manualmente os valores para mensagens. No computador do servidor, mantenha o arquivo em uma pasta acessível para selecioná-lo quando o instalador pedir.

## Instalar o adaptador no servidor dedicado

Extraia o ZIP completo do Project B no computador que hospeda o servidor dedicado. Mantenha a pasta `server-plugin` e a pasta `scripts` juntas dentro da extração.

1. Abra `scripts\Install-ProjectB-BotEsp.ps1` com PowerShell. O script solicita elevação de administrador.
2. Na primeira janela, selecione o arquivo `bot-esp-server-config.json` gerado pelo overlay. No mesmo PC, ele costuma estar em `%LOCALAPPDATA%\ProjectB`; em servidor remoto, selecione a cópia transferida com segurança.
3. Na janela seguinte, selecione a pasta **plugins** do CounterStrikeSharp no servidor. O caminho termina em:

   `game\csgo\addons\counterstrikesharp\plugins`

   Selecione a própria pasta `plugins`, não a pasta `counterstrikesharp` e não a pasta `ProjectB.Cs2Adapter`.
4. Na última janela, selecione `ProjectBObserver.json` em:

   `game\csgo\addons\counterstrikesharp\configs`

   Se ainda não existir, deixe o nome `ProjectBObserver.json` no campo do diálogo e salve dentro de `configs`.

O instalador copia `ProjectB.Cs2Adapter.dll` e `ProjectB.Contracts.dll` para a pasta própria `ProjectB.Cs2Adapter`, mescla os campos Bot ESP e faz backup datado se a configuração já existir. Não substitui DLLs do CounterStrikeSharp.

Ao terminar, reinicie o servidor dedicado para carregar o plugin.

## Regra de firewall no modo remoto

No computador do overlay, permita a porta TCP 5106 somente a partir do IP privado/VPN do servidor. Abra PowerShell como administrador e substitua o endereço de exemplo pelo IP informado em **IP do servidor dedicado**:

```powershell
New-NetFirewallRule -DisplayName "Project B Bot ESP TCP 5106" -Direction Inbound -Action Allow -Protocol TCP -LocalPort 5106 -RemoteAddress "100.91.10.20" -Profile Any
```

A regra restringe a origem ao IP do servidor. Não crie redirecionamento de porta no roteador. Se o IP da VPN mudar, atualize a configuração do overlay e a regra de firewall.

Para voltar ao modo local, selecione **Este computador (local)** e clique em **Aplicar rede**. A regra específica de firewall pode ser removida quando não for mais necessária:

```powershell
Remove-NetFirewallRule -DisplayName "Project B Bot ESP TCP 5106"
```

## Testar na partida

1. Deixe o overlay aberto e confirme **GSI CONECTADO**.
2. Inicie/reinicie o servidor dedicado com CounterStrikeSharp.
3. Entre nesse servidor com a mesma conta/nick identificada pelo GSI.
4. Adicione bots adversários.
5. Pressione `Ctrl+Shift+E` ou clique em **ABRIR ESP**.
6. Verifique as caixas dos bots que passam pelas três traces de visibilidade.

Atalhos:

- `Ctrl+Shift+E`: mostrar/ocultar ESP.
- `Ctrl+Shift+O`: mostrar/ocultar a janela principal.
- `Ctrl+Shift+Q`: encerrar o Project B.

## Diagnóstico

- **GSI conectado, mas aguardando servidor:** o plugin ainda não carregou, o JSON não foi aplicado, o servidor não consegue alcançar o IP do overlay ou a porta 5106 está bloqueada.
- **Receiver não inicia:** confirme que o IP do overlay pertence a uma interface ativa deste computador e que a porta 5106 está livre.
- **HTTP 403 / origem bloqueada:** o IP de origem do servidor não corresponde ao IP permitido no overlay.
- **HTTP 401:** o token do JSON do servidor não corresponde ao token desta instalação do overlay. Gere novamente o JSON e transfira-o de forma segura.
- **Identidade do observador não corresponde:** confirme que o SteamID/nick no GSI é o mesmo da conta que entrou no servidor dedicado e no arquivo de configuração.
- **Nenhuma caixa:** confirme bots vivos no time adversário e consulte o log do CounterStrikeSharp. Os alvos atrás de obstáculos são descartados.
- **Plugin não carrega:** confira os logs do CounterStrikeSharp e confirme que as duas DLLs estão em `plugins\ProjectB.Cs2Adapter`.

## Limites e segurança

- O receiver local usa loopback. O modo remoto só vincula um IPv4 privado/VPN específico e aceita uma única origem autorizada.
- O bearer token é validado em comparação de tempo constante. Ele não substitui a necessidade de um túnel criptografado no modo remoto.
- Nunca exponha TCP 5106 à internet e nunca use IP público no modo remoto.
- O endpoint do servidor é o IP do computador do overlay. O IP do servidor dedicado é usado como origem permitida.
- O observador humano é apenas a câmera/identidade. O overlay recebe bots e humanos adversários visíveis confirmados pelo servidor.
- A CI valida compilação e testes automatizados, mas não inicializa o servidor dedicado nem prova o funcionamento end-to-end. O aceite final ocorre na sessão privada de teste.
