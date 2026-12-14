# Comandos 4–5 — overlay Bot ESP, pacote e teste

## Comando 4 — caixas 2D em perspectiva

- O plugin CounterStrikeSharp envia a câmera de um único observador humano e somente bots vivos do time adversário.
- A caixa é calculada a partir dos oito cantos do volume de colisão informado pelo servidor.
- Uma janela WPF de tela inteira, transparente, topmost e click-through desenha as caixas, nome e HP.
- Atalho global `Ctrl+Shift+E` mostra/oculta a camada; o botão **ESP BOT** na HUD faz o mesmo.
- Não existe teste de oclusão, então os alvos bot enviados podem permanecer visíveis atrás de paredes. Não são transmitidas coordenadas de outros humanos pela rota Bot ESP.

## Comando 5 — pacote e aceite

- O pacote 0.13.0 contém o executável, DLL do adaptador, ProjectB.Contracts, script de mesclagem e documentação.
- Os testes automatizados cobrem snapshots válidos, IDs não bot, bots do mesmo time e bots mortos.
- A CI valida compilação e testes. A instalação do plugin e a partida com bots precisam ser verificadas no servidor dedicado local do usuário.
- O servidor dedicado precisa estar na mesma máquina do overlay nesta versão, pois o receiver só escuta em loopback.
- O modo de telemetria geral continua desativado por padrão; o Bot ESP não o habilita.

