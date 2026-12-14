# Project B — ESP Lab

## Objetivo

A janela ESP Lab é uma cena de treinamento 2D e offline. Ela adapta ao WPF o cenário sintético do pacote SteamValveTrainingLab: jogador fictício, dois obstáculos e três alvos fictícios.

## Abrir

Com o Project B Overlay em execução, pressione:

- `Ctrl+Shift+E`: abrir/ocultar a janela ESP Lab.
- `Ctrl+Shift+O`: ocultar/mostrar a HUD principal.
- `Ctrl+Shift+Q`: encerrar o Project B.

Dentro do ESP Lab:

- **Ativar ESP / F1**: mostra os dois alvos de teste através dos obstáculos, com caixas 2D e linhas de referência.
- **Reposicionar alvos / R**: altera a posição inicial da animação.
- **Esc**: fecha a janela ESP Lab.

## Fonte dos dados e limites

O ESP Lab gera posições sintéticas dentro da própria janela. Os alvos se movem suavemente para exercitar a atualização visual. A cena não recebe coordenadas do CS2/GSI, não se conecta a outro processo e não representa jogadores reais ou uma partida.

A HUD GSI continua separada e não é alterada: mostra apenas os dados locais de partida recebidos pela integração GSI. O ESP Lab não adiciona dados de inimigos à HUD e não modifica o arquivo Logitech.

## Validação

A compilação Windows valida o XAML e o código C#. O teste visual final deve confirmar:
1. Abrir a janela com `Ctrl+Shift+E`.
2. Alternar ESP com o botão ou F1.
3. Ver os dois alvos laranja atrás dos obstáculos.
4. Pressionar R e observar as trajetórias mudarem.
5. Fechar com Esc e confirmar que a HUD/GSI continua conectada.
