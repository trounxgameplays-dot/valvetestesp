# WSV — cadeia de comandos 1 a 20

Branch: \`wsv/phase-01-baseline\`  
Base de código: Project B Overlay 0.13.0, commit \`fa3719ab0cf006c19b618ce3e66a73d3d6651166\`  
PR de validação documental: #1 (aberto como draft; não mesclado).

## Escopo desta entrega
Gerar um overlay de laboratório em tempo real alimentado pelo servidor. O overlay de jogo continua restrito a bots/agentes de teste. A telemetria de participantes humanos é usada no painel administrativo de mapa, timeline e auditoria, não para desenhar adversários humanos ocultos sobre o viewport do jogo.

Não fazer alterações de Registro, não mexer no GSI Logitech, não abrir listeners em \`0.0.0.0\` e não introduzir leitura/injeção no processo do cliente.

## Sequência e estado

| Nº | Prioridade / comando | Estado atual | Próxima evidência |
|---:|---|---|---|
| 1 | Auditar pasta de instalação e existência de fontes | **Concluído** — 3.340 entradas; há binários e recursos, não projetos/fontes do cliente. | Auditoria em \`WSV-INPUT-AUDIT.md\`. |
| 2 | Congelar GSI e portas | **Concluído** — Logitech 5000; Project B GSI 5105; Bot ESP 5106; API 5098. | Nenhuma alteração no arquivo Logitech. |
| 3 | Isolar trabalho WSV | **Concluído** — branch \`wsv/phase-01-baseline\` baseada em \`fa3719a\`. | Manter \`main\` intacta até aceite. |
| 4 | Validar contrato Bot ESP | **Já implementado** — \`BotEspSnapshot\` v1 e validador aceitam somente IDs \`bot-slot:\`, bots vivos e time adversário; os smoke tests cobrem alvos humanos, aliados e mortos inválidos. | Executar CI no branch/PR. |
| 5 | Captura de agentes no servidor | **Já implementado** — \`ProjectBObserverPlugin\` captura a câmera de um observador GSI e somente controladores que o servidor marca como bot. | Teste no servidor CounterStrikeSharp privado. |
| 6 | Receiver autenticado local | **Já implementado** — HTTP \`127.0.0.1:5106/bot-esp\`, token bearer por instalação, validação de tamanho e payload. | Confirmar listener no Windows alvo. |
| 7 | Projeção em tempo real | **Já implementado** — WPF transparente, caixas calculadas pela câmera/FOV e volumes 3D dos bots. | Medir estabilidade e alinhamento no monitor usado. |
| 8 | GSI, identidade e hotkeys | **Já implementado** — GSI do Project B em 5105 identifica o observador; atalhos \`Ctrl+Shift+E\`, \`Ctrl+Shift+O\`, \`Ctrl+Shift+Q\`. | Confirmar o SteamID do observador no servidor. |
| 9 | Instalação sem quebrar configurações existentes | **Já implementado** — script faz backup do JSON de servidor e mescla as chaves Bot ESP; Logitech GSI fica intacto. | Rodar o instalador e conferir backup. |
| 10 | Painel administrativo de participantes | **Já implementado na telemetria geral** — roster/mapa com IDs pseudônimos e filtros; canal separado do overlay bot-only. | Validar roster em sessão autorizada. |
| 11 | Calibração do mapa | **Já implementado** — landmarks administrativos, ajuste afim e limites de erro. | Calibrar cada mapa real usado. |
| 12 | Timeline de eventos | **Já implementado** — eventos de rodada, dano, morte e C4 correlacionados por tick. | Conferir eventos na sessão privada. |
| 13 | Workspace anti-cheat | **Já implementado** — candidatos explicáveis, evidências, revisão manual e estados de falso positivo. | Definir casos de teste e critérios com equipe. |
| 14 | Persistência e segurança | **Já implementado** — SQLite, exportação, HMAC, timestamps, nonce anti-replay e credenciais separadas. | Rever retenção e rotação dos segredos. |
| 15 | Cenários sintéticos e replay de testes | **Pendente** — ampliar os smoke tests para reproduzir sessões determinísticas e medir falsos positivos/negativos. | Relatório reproduzível por cenário. |
| 16 | Relay seguro para múltiplos servidores remotos | **Pendente** — 0.13.0 usa loopback; servidor e overlay precisam estar na mesma máquina. | Relay HTTPS/VPN autenticado, com isolamento por serverId e sessão. |
| 17 | Diagnóstico de ambiente Windows | **Script adicionado à branch** — verifica arquivos, tokens sem revelar valores, listeners, processo e plugin; não altera Registro/firewall. | Executar e revisar saída no host Windows. |
| 18 | Build e testes WSV | **Base 0.13.0 aprovada** — Actions run #147 passou nos 12 passos; o branch WSV ainda precisa de validação própria. | Workflow Windows x64 aprovado no PR. |
| 19 | Pacote e hashes | **Base 0.13.0 extraída e verificada** — EXE x64 e ZIP conferidos por SHA-256. | Gerar pacote WSV depois do relay e dos ajustes finais. |
| 20 | Aceite operacional e tutorial | **Parcial** — tutorial 0.13.0 existe; falta o teste de ponta a ponta no servidor e computador de destino. | Evidência de GSI, feed, caixas, logs e encerramento limpo. |

## Limitações conhecidas da versão-base 0.13.0
- O feed de overlay é bot-only.
- O receiver Bot ESP escuta apenas em loopback \`127.0.0.1:5106\`; não serve para servidores remotos.
- O adaptador exige um servidor dedicado CounterStrikeSharp e não é um plugin para a pasta do executável do cliente.
- O GSI Logitech em \`localhost:5000\` é independente; não o sobrescrever.
- O primeiro teste exige servidor dedicado e overlay na mesma máquina Windows.

## Critério de aceite
1. GSI existente permanece funcional e não há colisão de portas.
2. O servidor é a origem autoritativa dos dados dos agentes de teste.
3. Overlay acompanha apenas bots/agentes de laboratório aceitos pelo contrato.
4. A visão administrativa de participantes humanos permanece separada do overlay de jogo.
5. Logs e diagnóstico não exibem tokens, SteamIDs completos ou segredos.
6. Build, smoke tests, hash do artefato e tutorial acompanham o pacote final.
7. Desligar overlay e plugin encerra listeners e timers sem deixar configuração órfã.
