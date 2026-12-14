# Comandos 1–3 — identidade GSI, contrato Bot ESP e receiver local

## Comando 1 — identidade GSI

- O parser GSI continua validando o token local e mesclando atualizações delta.
- Agora também projeta `provider.steamid` para identificar a conta humana da câmera.
- O ESP não usa GSI `allplayers_*`; GSI é usado somente para vincular o nick/SteamID local.

## Comando 2 — contrato bot-only

- O contrato `BotEspSnapshot` contém uma identidade de observador humana, a câmera do observador e uma lista chamada `EnemyBots`.
- Cada alvo precisa ter ID prefixado por `bot-slot:`, time T/CT diferente do observador, HP positivo e `IsAlive=true`.
- O contrato rejeita IDs não identificados como bot, bots do mesmo time, dados não finitos e limites de colisão inválidos.

## Comando 3 — receiver loopback

- O receiver Bot ESP escuta em `127.0.0.1:5106/bot-esp`, separado da GSI em `127.0.0.1:5105/gsi`.
- Um token aleatório por instalação é salvo em `%LOCALAPPDATA%\ProjectB\bot-esp-token.txt`.
- O arquivo `bot-esp-server-config.json` é gerado após GSI identificar o SteamID do observador. Ele contém o endpoint local, token, SteamID e intervalo.
- O receiver valida Bearer token e o contrato Bot ESP. Não aceita conexões externas à máquina.

