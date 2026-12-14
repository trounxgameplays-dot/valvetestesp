# Project B — GSI HUD + Bot ESP (cinco comandos)

Esta linha de entrega evolui o overlay GSI existente e adiciona um feed Bot ESP separado de um servidor dedicado CounterStrikeSharp autorizado.

1. **Comando 1 — identidade e contrato:** extrai `provider.steamid` do GSI; adiciona `BotEspSnapshot` com uma câmera humana e uma lista `EnemyBots` restrita por validação a IDs `bot-slot:`, time adversário e bots vivos.
2. **Comando 2 — captura no servidor:** o plugin procura um único observador humano pelo SteamID, usa sua câmera e inclui somente controladores para os quais `IsBot == true` e cujo time é o adversário. O modo funciona sem habilitar a telemetria geral de jogadores.
3. **Comando 3 — transporte local autenticado:** o overlay gera um token aleatório e escuta somente em `127.0.0.1:5106/bot-esp`; o servidor dedicado local envia snapshots Bot ESP com Bearer token. A integração GSI continua isolada na porta 5105.
4. **Comando 4 — caixas em perspectiva:** uma janela WPF transparente e click-through projeta os oito cantos dos volumes de colisão dos bots em caixas 2D, com nome/time/HP. Não faz teste de oclusão, portanto caixas dos bots enviados podem continuar visíveis atrás de paredes.
5. **Comando 5 — pacote e aceitação:** compila o EXE, o plugin e o ZIP com documentação; testa o validador bot-only e preserva a HUD GSI. O teste real é executado no servidor dedicado privado local com bots.

O Bot ESP não é alimentado pelo cenário sintético TrainingLab nem pela leitura posterior de demos. Ele depende do adaptador CounterStrikeSharp no servidor dedicado. O primeiro pacote exige que servidor e overlay estejam na mesma máquina; não expõe o receiver na LAN.
