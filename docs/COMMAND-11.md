# Comando 11 — tutorial completo de instalação e execução

Este guia leva da instalação no Windows até a primeira telemetria real de um servidor CS2 dedicado autorizado. Siga a ordem e não habilite a transmissão antes de concluir as verificações de segurança e calibração.

> **Limite importante:** a CI comprova compilação e testes automatizados. Ela não conecta automaticamente ao seu servidor, não configura DNS/certificado/firewall e não calibra mapas. A primeira conexão real só acontece depois da instalação do plugin, configuração dos segredos e calibração no servidor que você administra.

## 1. Entenda onde cada componente roda

Há três componentes que podem estar na mesma máquina ou separados:

| Componente | Onde fica | Função |
|---|---|---|
| Project B API | Windows que hospeda a API | Recebe dados, valida credenciais, distribui SignalR e grava SQLite |
| Project B Observer | Seu PC de operação | Mostra jogadores, mapa, eventos, análises, auditoria e exportações |
| Project B CS2 Adapter | Servidor dedicado CS2 | Lê dados autorizados do servidor via CounterStrikeSharp e envia para a API |

**Instalação simples:** API e Observer no mesmo Windows. O servidor CS2 pode estar nesse computador ou em outro host.

**Instalação separada:** API no host Windows, Observer no seu PC e plugin no servidor CS2. Nesse cenário, o endereço da API usado pelos equipamentos remotos precisa ser HTTPS.

O produto é um observador externo baseado em dados do servidor dedicado. Não instala módulo no cliente CS2, não lê memória do processo do jogo, não injeta código e não cria overlay dentro da partida.

## 2. Requisitos

### Windows / operador

- Windows x64.
- Permissão para instalar programas.
- Espaço em disco para os executáveis e o banco de dados.
- Acesso ao artefato publicado no repositório privado Project B.

O instalador publica os aplicativos de forma autocontida. Não é necessário instalar o runtime .NET para executar o pacote. O SDK .NET 10 é necessário apenas para compilar o código-fonte.

### Servidor CS2

- Um servidor dedicado CS2 que você possui ou está autorizado a administrar.
- Metamod:Source instalado.
- CounterStrikeSharp compatível com CounterStrikeSharp.API 1.0.381 e a API mínima indicada pelo plugin.
- Acesso aos arquivos do servidor e à configuração de administradores.
- Relógio do Windows/servidor sincronizado. A assinatura HMAC aceita no máximo 90 segundos de diferença.

### Rede

- Quando API e plugin estão no mesmo computador, pode ser usado http://127.0.0.1:5098/.
- Quando o plugin ou Observer está em outra máquina, use um endpoint HTTPS confiável, com proxy reverso ou VPN privada com TLS.
- Restrinja o endpoint e o firewall aos hosts autorizados. Não publique a API por HTTP simples na internet.

A API escuta em 127.0.0.1:5098 por padrão. O instalador não cria endereço público, certificado, proxy reverso ou regra de firewall.

## 3. Baixar e instalar o Project B

1. No GitHub, abra a execução mais recente aprovada de **Build Windows x64** do repositório.
2. Baixe o artefato de release que contém ProjectB-Setup-0.10.0-rc1.exe.
3. Confira que o arquivo veio da execução do repositório correto. A versão atual não possui assinatura Authenticode; o Windows pode mostrar aviso de editor desconhecido.
4. Execute o instalador. Escolha os componentes necessários:
   - **Project B Observer:** interface do operador.
   - **API local de telemetria:** serviço que recebe os dados.
   - **Plugin para servidor CS2 dedicado:** arquivos para copiar ao servidor.
   - **Documentação, scripts e exemplos:** guias e ferramentas PowerShell.
5. O caminho padrão de instalação é C:\Program Files\Project B.
6. Abra o menu Iniciar e confirme que aparecem os atalhos do Project B.

Não desative o antivírus nem baixe DLLs avulsas de sites não relacionados ao repositório. Se o Windows bloquear o arquivo, confirme primeiro a origem do artefato e a integridade do download.

### Conferir os arquivos instalados

Abra o PowerShell e execute:

~~~powershell
& "$env:ProgramFiles\Project B\scripts\Test-ProjectBInstallation.ps1"
~~~

O resultado deve mostrar [OK] para Observer, API, adaptador CS2 e modelo de configuração. A verificação de saúde da API pode aparecer como aviso até você iniciá-la.

## 4. Gerar os quatro segredos

A API exige quatro valores diferentes, cada um com pelo menos 32 caracteres:

| Variável | Quem usa | Permissão |
|---|---|---|
| PROJECTB_API_TOKEN | Observer / operador | Consulta, revisão, auditoria, armazenamento e exportação |
| PROJECTB_READER_TOKEN | Integração somente leitura | Consulta e SignalR, sem alterações |
| PROJECTB_SERVER_TOKEN | Plugin CS2 | Envio de snapshots e lotes de eventos |
| PROJECTB_SIGNING_SECRET | Plugin CS2 e API | Assinatura HMAC independente do Bearer token |

Os quatro valores precisam ser distintos. O PROJECTB_SERVER_ID também deve ser exatamente o mesmo na API, no Observer e no arquivo do plugin.

Para gerar uma senha aleatória no Windows PowerShell, execute o bloco abaixo quatro vezes. Cada execução produz um valor novo:

~~~powershell
$bytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rng.GetBytes($bytes)
    [Convert]::ToBase64String($bytes)
}
finally {
    $rng.Dispose()
}
~~~

Gere um valor para cada segredo e mantenha-os em um gerenciador de senhas. Não os coloque no Git, em capturas de tela, em logs ou nesta conversa. O token do operador deverá ser digitado novamente na estação desktop quando API e Observer estiverem separados.

## 5. Configurar credenciais no Windows

O instalador inclui Configure-ProjectB.ps1. Ele solicita os segredos como entrada protegida, sem exibi-los enquanto são digitados, valida o tamanho e impede que os quatro segredos da API sejam iguais.

### Opção A — API e Observer no mesmo computador

1. Abra o menu Iniciar.
2. Execute **Configurar credenciais (API ou desktop)**.
3. Deixe o modo padrão Combined.
4. Informe um identificador curto, por exemplo cs2-scrim-01. Use o mesmo texto em todos os componentes.
5. Informe a URL local http://127.0.0.1:5098/.
6. Digite os quatro segredos diferentes quando forem solicitados.
7. Feche e reabra os aplicativos.

O script salva as variáveis no perfil do Windows atual. Elas não são criptografadas pelo script; proteja a conta Windows e não compartilhe o perfil.

### Opção B — API em uma máquina e Observer em outra

Na máquina que executará a API, abra o PowerShell com a conta Windows que será dona do processo e execute:

~~~powershell
& "$env:ProgramFiles\Project B\scripts\Configure-ProjectB.ps1" -Role ApiHost
~~~

Informe o mesmo serverId, a URL HTTPS publicada da API e os quatro segredos.

Na máquina do operador, execute:

~~~powershell
& "$env:ProgramFiles\Project B\scripts\Configure-ProjectB.ps1" -Role Desktop
~~~

Informe o mesmo serverId, a URL HTTPS da API e **o mesmo PROJECTB_API_TOKEN do operador** configurado no host da API. O modo Desktop não pede nem grava o token do servidor ou o segredo HMAC.

Se a API rodar como serviço Windows sob outra conta, configure as variáveis no perfil/ambiente dessa conta de serviço. Configurar no seu usuário e executar o serviço como outro usuário não transfere os valores automaticamente.

### Atualização das variáveis do Windows

O script grava variáveis no escopo do usuário. Aplicativos que já estavam abertos não recebem automaticamente as alterações. Feche e reabra o terminal, a API e o Observer. Se os atalhos do menu Iniciar ainda não enxergarem os valores, saia e entre novamente no Windows.

## 6. Iniciar e validar a API

Na máquina da API:

1. Entre com a mesma conta Windows que recebeu as variáveis.
2. Abra o menu Iniciar.
3. Execute **Iniciar API do Project B**.
4. Mantenha a janela aberta. Ela mostra os logs e mantém a API em execução.
5. Em um navegador da própria máquina, abra:

~~~text
http://127.0.0.1:5098/health
~~~

O retorno esperado é um JSON com status "ok", serviço ProjectB.Telemetry.Api e databaseReady true.

Também é possível testar no PowerShell:

~~~powershell
Invoke-RestMethod -Uri "http://127.0.0.1:5098/health" | Format-List
~~~

Se a API encerrar imediatamente, confira se todas estas variáveis estão definidas para a conta que iniciou o processo:

- PROJECTB_SERVER_ID
- PROJECTB_API_TOKEN
- PROJECTB_READER_TOKEN
- PROJECTB_SERVER_TOKEN
- PROJECTB_SIGNING_SECRET

A API não inicia com segredo ausente, menor que 32 caracteres ou repetido entre as funções.

### Banco de dados

O caminho padrão é:

~~~text
%LOCALAPPDATA%\ProjectB\data\projectb-telemetry.sqlite3
~~~

O banco pertence à conta Windows que executa a API. Para escolher outra pasta, defina PROJECTB_DATA_DIR; para escolher um arquivo específico, use PROJECTB_DATABASE_PATH. A conta do processo precisa ter permissão de leitura e gravação. Use disco local, não pasta de rede compartilhada.

## 7. Abrir o Observer

1. Na mesma máquina, execute **Project B Observer** pelo menu Iniciar.
2. Em uma estação separada, use o modo Desktop do configurador antes de abrir o Observer.
3. Confira a URL da API, o serverId e o token do operador.
4. A tela de status deve indicar que a API está acessível.
5. O aplicativo tenta SignalR e faz fallback por HTTP quando necessário.

Sem snapshots ainda, a lista de jogadores e o mapa podem permanecer vazios. Isso é esperado antes de ativar o plugin e configurar uma calibração real.

## 8. Instalar o adaptador no servidor CS2

Faça esta parte somente no servidor dedicado que você administra.

### 8.1 Copiar os arquivos do plugin

No computador onde o pacote foi instalado, abra:

~~~text
C:\Program Files\Project B\cs2-adapter
~~~

Copie os arquivos do adaptador para uma pasta no servidor CS2:

~~~text
<CS2>\game\csgo\addons\counterstrikesharp\plugins\ProjectB.Cs2Adapter\
~~~

Mantenha juntos os arquivos do Project B publicados, incluindo:

- ProjectB.Cs2Adapter.dll
- ProjectB.Contracts.dll
- ProjectB.Cs2Adapter.deps.json

Não copie DLLs do próprio CounterStrikeSharp/framework para substituir as versões instaladas pelo servidor.

### 8.2 Criar a configuração local do servidor

Copie:

~~~text
C:\Program Files\Project B\server-config\ProjectBObserver.example.json
~~~

para:

~~~text
<CS2>\game\csgo\addons\counterstrikesharp\configs\ProjectBObserver.json
~~~

Edite a cópia no servidor. Exemplo estrutural:

~~~json
{
  "apiUrl": "https://SEU-ENDERECO-HTTPS/",
  "serverToken": "COLOQUE_AQUI_PROJECTB_SERVER_TOKEN",
  "signingSecret": "COLOQUE_AQUI_PROJECTB_SIGNING_SECRET",
  "serverId": "cs2-scrim-01",
  "matchId": "scrim-2026-12-14-01",
  "captureIntervalMs": 500,
  "allowLiveMatchTelemetry": false,
  "maps": {}
}
~~~

Regras:

- Se o servidor CS2 e a API estiverem no mesmo computador, apiUrl pode ser http://127.0.0.1:5098/.
- Se estiverem em máquinas diferentes, use o endpoint HTTPS confiável da API.
- serverToken deve ser exatamente o PROJECTB_SERVER_TOKEN do host da API.
- signingSecret deve ser exatamente o PROJECTB_SIGNING_SECRET do host da API.
- serverId deve ser idêntico ao PROJECTB_SERVER_ID da API e do Observer.
- Crie um matchId diferente para cada partida/sessão que deseja separar.
- captureIntervalMs aceita de 250 a 2000 ms; 500 ms é o padrão.
- Mantenha allowLiveMatchTelemetry como false durante a instalação e calibração.

Não coloque PROJECTB_API_TOKEN ou PROJECTB_READER_TOKEN no servidor CS2. Não coloque segredos reais no repositório.

### 8.3 Dar permissão de calibração ao administrador

No servidor, abra:

~~~text
<CS2>\game\csgo\addons\counterstrikesharp\configs\admins.json
~~~

Adicione uma entrada para seu próprio administrador, preservando os demais administradores já existentes:

~~~json
{
  "Project B calibration admin": {
    "identity": "SEU_STEAMID64",
    "flags": ["@projectb/calibrate"]
  }
}
~~~

Se o arquivo já tiver outras entradas, mescle esse objeto no JSON existente; não substitua o arquivo inteiro. Use sua própria identidade administrativa. A permissão @projectb/calibrate é necessária para iniciar, marcar, consultar, finalizar ou cancelar a calibração.

### 8.4 Carregar o plugin

Reinicie o servidor dedicado ou use o mecanismo de carregamento/reload já utilizado na sua instalação CounterStrikeSharp.

Confira os logs do servidor. Se a configuração ainda estiver com allowLiveMatchTelemetry: false, o plugin deve informar que a exportação está desativada e que os comandos de calibração permanecem disponíveis.

Se o plugin não carregar, confira:
- se Metamod e CounterStrikeSharp estão funcionando;
- se os arquivos do Project B estão na pasta plugins/ProjectB.Cs2Adapter/;
- se o JSON está válido e no caminho configs/ProjectBObserver.json;
- se o serverId, os dois segredos e a URL estão corretos.

## 9. Preparar a imagem real do mapa

A calibração usa uma imagem local do radar/mapa visto de cima. O Project B não baixa, inventa nem inclui mapas proprietários.

1. Obtenha uma imagem que você tenha autorização para utilizar.
2. Use o radar completo, sem recortar ou acrescentar margens.
3. Coloque a imagem na pasta:

~~~text
%LOCALAPPDATA%\ProjectB\maps
~~~

4. Nomeie o arquivo exatamente com o nome do mapa do servidor. Exemplos: de_mirage.png, de_ancient.png ou de_anubis.png.
5. O formato aceito é PNG, JPG ou JPEG.
6. Se a telemetria ainda estiver desligada e o Observer não souber o nome do mapa, defina PROJECTB_MAP_NAME no perfil do Windows para o nome exato, sem a extensão. Exemplo:

~~~powershell
[Environment]::SetEnvironmentVariable("PROJECTB_MAP_NAME", "de_mirage", "User")
~~~

Depois feche e reabra o Observer. Se alterar a imagem, trocar o enquadramento ou recortar o arquivo após calibrar, faça uma nova calibração.

## 10. Calibrar o mapa com posições reais

A calibração associa cada ponto clicado na imagem à posição real do administrador dentro do servidor. Não use coordenadas estimadas, mapas diferentes ou pontos imaginários.

### 10.1 Iniciar

1. Abra o Observer e confirme que a imagem correta está visível.
2. Entre no servidor CS2 com o administrador autorizado.
3. No jogo, abra o console ou use o chat.
4. Execute:

~~~text
css_projectb_calibrate_start
~~~

Também é possível usar o atalho de chat !projectb_calibrate_start.

Execute os comandos dentro do jogo, como o administrador que possui @projectb/calibrate; eles precisam da posição real do pawn desse administrador.

### 10.2 Registrar os pares de pontos

Para cada landmark:

1. No Observer, ative **PICK MAP POINT**.
2. Clique em um ponto reconhecível da imagem.
3. O Observer copia um comando semelhante a:

~~~text
css_projectb_calibrate_mark 0.235000 0.710000
~~~

4. Vá até exatamente o mesmo local físico dentro do mapa CS2. Use um ponto preciso e repetível, não uma área aproximada.
5. Execute no console do jogo o comando copiado. Também pode usar o formato de chat !projectb_calibrate_mark 0.235000 0.710000.
6. Confira a confirmação Recorded P... no jogo.
7. Repita o processo em outros landmarks.

mapX e mapY são coordenadas normalizadas da imagem: 0 é a borda esquerda/topo e 1 é a borda direita/base. O ponto escolhido no Observer e o local onde o administrador está no servidor devem representar o mesmo lugar.

### 10.3 Quantidade e distribuição

- Mínimo obrigatório: 4 pontos não colineares.
- Recomendado: 6 a 10 pontos.
- Distribua os pontos por diferentes regiões do mapa, incluindo áreas externas.
- Evite quatro pontos próximos entre si.
- Não reutilize o mesmo ponto físico.
- Não troque a imagem durante a sessão.

Depois dos pontos, consulte:

~~~text
css_projectb_calibrate_status
~~~

Quando houver pelo menos quatro pontos bem distribuídos, finalize:

~~~text
css_projectb_calibrate_finish
~~~

O plugin ajusta uma transformação afim por mínimos quadrados e grava os pontos e o resultado no ProjectBObserver.json do servidor. A gravação é bloqueada quando o erro RMS passa de 1,5% ou o erro máximo passa de 4% da extensão normalizada do mapa.

Se a validação falhar, não habilite a telemetria. Confira se cada clique corresponde ao local físico correto, se a imagem está inteira e se os pontos estão bem distribuídos. Cancele a sessão com css_projectb_calibrate_cancel e refaça os pares incorretos. A calibração salva anteriormente não é substituída por uma sessão cancelada.

Cada mapa precisa da própria calibração. Calibre novamente os mapas que ainda não possuem uma transformação medida.

## 11. Ativar a transmissão ao vivo

Somente depois que:
- o servidor estiver autorizado e privado;
- API e servidor tiverem os mesmos serverId, serverToken e signingSecret;
- o endpoint remoto estiver em HTTPS;
- o relógio do servidor estiver sincronizado;
- a calibração do mapa tiver sido salva e validada;

edite o arquivo local ProjectBObserver.json no servidor e altere:

~~~json
"allowLiveMatchTelemetry": true
~~~

Salve e recarregue o plugin usando o mecanismo CounterStrikeSharp já usado pelo servidor, ou reinicie o servidor dedicado.

O plugin envia snapshots de jogadores a cada intervalo configurado e envia lotes de eventos de partida. Os eventos suportados incluem início de round, dano, morte, plant/defuse/explosão da C4. A API valida o Bearer token, a assinatura HMAC, o timestamp, o nonce e o servidor antes de aceitar os dados.

O nonce é único e fica registrado no SQLite por três minutos; tentativas repetidas são rejeitadas inclusive depois de reiniciar a API. A assinatura não substitui HTTPS: ela autentica e protege a integridade da mensagem, mas não criptografa a conexão.

## 12. Confirmar que a conexão é real

Faça a validação com uma partida ou sessão de teste no servidor que você administra.

1. Na janela da API, confirme que não há erros de credenciais, assinatura, HTTPS ou banco.
2. No Observer, confirme que o status da API está conectado.
3. Confirme que a lista de jogadores mostra os jogadores que estão realmente no servidor.
4. Confira se as posições aparecem no local plausível do mapa e se acompanham o deslocamento do jogador.
5. Teste uma rodada, dano, eliminação e um evento de objetivo. Confira os eventos no painel de timeline.
6. Abra a área de análise. Os sinais são candidatos explicáveis para revisão, não prova automática de trapaça ou motivo automático para punir alguém.
7. Abra **STORAGE & EXPORTS**. Confira se o banco registra snapshots, eventos, sinais e auditoria.
8. Faça uma exportação CSV ou JSON de uma sessão de teste.

Alguns retornos úteis:

| Rota | O que confirma |
|---|---|
| GET /health | API inicializada e banco disponível; não exige Bearer token |
| GET /api/v1/snapshot | Snapshot mais recente; pode retornar 204 antes do primeiro envio |
| GET /api/v1/events?limit=50 | Eventos recentes |
| GET /api/v1/detections?limit=50 | Sinais de análise |
| GET /api/v1/storage | Estatísticas do banco; requer operador |
| GET /api/v1/audit?limit=100 | Histórico de operações; requer operador |
| GET /api/v1/exports/events?format=csv | Exportação; requer operador |

As rotas /api/v1/... exigem token Bearer. Use o token de leitura para consultas, e o token de operador para armazenamento, auditoria, revisão e exportação. Não cole o token em uma URL.

## 13. Solução de problemas

### A API fecha ao iniciar ou informa variável ausente

Execute Configure-ProjectB.ps1 como a mesma conta Windows que inicia a API. Confirme as cinco variáveis obrigatórias e abra um novo processo de terminal. Se necessário, saia e entre novamente no Windows.

### O health não abre em localhost:5098

Confira se a janela Iniciar API do Project B continua aberta. Verifique se outro programa já usa a porta 5098. Consulte os logs da API antes de alterar portas ou regras de firewall.

### HTTP 401 / server_authentication_required

O serverToken do JSON do servidor não corresponde ao PROJECTB_SERVER_TOKEN da API, está ausente ou tem menos de 32 caracteres.

### HTTP 401 / assinatura inválida ou repetida

Confira se o signingSecret é exatamente igual ao PROJECTB_SIGNING_SECRET da API. Confirme que o relógio do host CS2 está sincronizado e que os headers não são removidos por algum proxy. Não reutilize manualmente uma assinatura ou nonce.

### HTTP 400 / https_required_for_remote_api_requests

O plugin está tentando acessar a API remotamente por HTTP. Configure um endpoint HTTPS confiável e use esse endereço no apiUrl do servidor e no PROJECTB_API_URL do Observer remoto.

### HTTP 403 / servidor diferente

O serverId precisa coincidir, caractere por caractere, entre PROJECTB_SERVER_ID, o JSON serverId do servidor e o ID usado no Observer.

### API conectada, mas o mapa ou os jogadores não aparecem

Confirme allowLiveMatchTelemetry: true, o nome exato do mapa e se a imagem está na pasta configurada. Sem calibração válida para aquele mapa, o plugin não envia posições. Se a telemetria estiver desligada, o mapa também pode precisar de PROJECTB_MAP_NAME.

### O plugin informa que não existe calibração válida

Repita a calibração naquele mapa. Não copie os limites de outro servidor ou de outra imagem. Confirme que o arquivo salvo é o mesmo ProjectBObserver.json carregado pelo plugin.

### Eventos não aparecem

Confirme que o plugin foi carregado sem erro, que allowLiveMatchTelemetry está ativo, que o endpoint/credenciais estão corretos e que a sessão está acontecendo no servidor configurado. Consulte os logs do servidor e da API.

### SQLite não grava

Confirme que a conta que executa a API tem permissão de leitura e gravação na pasta de dados. Evite usar compartilhamento de rede ou uma pasta protegida do Program Files. Verifique espaço livre no disco.

### Observer não autentica após configurar

Confirme se o token é o PROJECTB_API_TOKEN de operador, e não o token de leitura ou o token do servidor. Feche e reabra o Observer depois de atualizar as variáveis.

## 14. Encerramento correto

1. Termine a sessão no servidor.
2. Desative a transmissão no JSON (allowLiveMatchTelemetry: false) e recarregue o plugin, quando não quiser mais enviar dados.
3. Feche o Observer.
4. Na janela da API, pressione Ctrl+C para encerrar normalmente.
5. Aguarde o processo terminar antes de copiar ou atualizar os arquivos do banco.

O script Stop-ProjectBApi.ps1 existe como alternativa administrativa caso você tenha perdido a janela da API. Prefira Ctrl+C para o encerramento normal.

## 15. Backup e atualização

O banco usa SQLite em modo WAL. Não copie somente o arquivo projectb-telemetry.sqlite3 enquanto a API está ativa.

Para um backup simples e seguro antes de atualizar:

1. Encerre a API com Ctrl+C.
2. Faça uma cópia de toda a pasta %LOCALAPPDATA%\ProjectB\data, incluindo qualquer arquivo -wal ou -shm que ainda exista.
3. Preserve também as imagens em %LOCALAPPDATA%\ProjectB\maps.
4. Preserve o ProjectBObserver.json e o admins.json locais do servidor.
5. Execute o novo instalador e instale os componentes atualizados.
6. Reinicie API e plugin e repita a validação de health, autenticação e telemetria.

A desinstalação do programa não deve ser usada como rotina para apagar o banco ou mapas. Guarde o backup fora da pasta de instalação.

## 16. Critério de conclusão

A instalação só pode ser considerada operacional no seu ambiente quando todos estes pontos forem verdadeiros:

- [ ] API inicia e responde status: ok.
- [ ] Observer autentica usando o token de operador.
- [ ] Plugin carrega no servidor CS2 autorizado.
- [ ] API e plugin compartilham o mesmo serverId, token do servidor e segredo HMAC.
- [ ] Telemetria remota usa HTTPS.
- [ ] O mapa real foi calibrado com pelo menos quatro pontos medidos e passou pelos limites de erro.
- [ ] Snapshots e posições reais chegam ao Observer.
- [ ] Timeline recebe eventos reais da partida.
- [ ] Dados são persistidos no SQLite e sobrevivem a um reinício controlado da API.
- [ ] Auditoria e exportação funcionam.

**O que a entrega 11 comprova:** o tutorial e os procedimentos estão documentados no repositório e incluídos no pacote de release. A instalação e a primeira conexão real ainda dependem dos passos executados no seu Windows e no servidor dedicado; não serão declaradas concluídas apenas porque o build passou.
