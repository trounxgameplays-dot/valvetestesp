# WSV — cadeia de comandos 1 a 20

Branch: \`wsv/phase-01-baseline\`  
Base: Project B Overlay 0.13.0, commit \`fa3719ab0cf006c19b618ce3e66a73d3d6651166\`  
Objetivo: entregar um executável Windows x64, overlay em tempo real para agentes de teste e ferramentas administrativas anti-cheat, preservando o GSI atual.

## Regras de execução
- Cada comando termina com alteração revisável, build/teste ou evidência concreta.
- Trabalhar na branch WSV; não alterar \`main\` até a validação final.
- Preservar o Logitech GSI em \`localhost:5000\`, o GSI Project B em \`5105\`, Bot ESP em \`5106\` e API em \`5098\`.
- Não aplicar alterações de Registro, firewall ou permissões globais sem necessidade demonstrada.
- O overlay de jogo mostra agentes/bots de laboratório recebidos pelo servidor. A visão de todos os participantes humanos pertence ao painel administrativo de mapa/timeline, não a uma camada que revele adversários ocultos durante o jogo.
- Não usar leitura/injeção no processo do jogo como fonte de coordenadas. O feed vem do servidor autorizado e é autenticado.

## Sequência

| Nº | Prioridade / entrega | Resultado verificável |
|---:|---|---|
| 1 | Auditoria dos arquivos recebidos | Inventário, GSI e ausência de fontes locais registrados em \`WSV-INPUT-AUDIT.md\`. **Concluído.** |
| 2 | Congelar a configuração GSI e o mapa de portas | Logitech 5000, Project B GSI 5105, Bot ESP 5106 e API 5098 documentados. **Concluído na auditoria.** |
| 3 | Criar branch de trabalho isolada | \`wsv/phase-01-baseline\` criada a partir de \`fa3719a\`. **Concluído.** |
| 4 | Validar e fixar o contrato já existente | Reutilizar `BotEspSnapshot` v1 e `BotEspSnapshotValidator` (câmera + `EnemyBots` com IDs `bot-slot:`); adicionar testes de compatibilidade sem criar esquema duplicado. |
| 5 | Separar o receiver WSV do GSI | Novo endpoint local autenticado, limites de payload, timeout, validação JSON e rejeição de mensagens obsoletas. |
| 6 | Consolidar a captura no adaptador do servidor | Captura apenas dos agentes/bots permitidos na sessão; identidade do servidor e sessão verificadas; nunca aceitar dados enviados pelo cliente como fonte autoritativa. |
| 7 | Implementar transporte resiliente | Envio periódico, fila limitada, reconexão, backoff e contadores de pacotes enviados/perdidos. |
| 8 | Integrar a câmera do observador | Posição, ângulos, FOV e viewport com validação; conversão para o espaço de tela. |
| 9 | Integrar o overlay em janela separada | WPF transparente/click-through, alinhamento com monitor/janela, sem injeção ou alteração do processo do jogo. |
| 10 | Corrigir ciclo de vida e hotkeys | Ativar/desativar, ocultar/exibir, fechar com segurança; não capturar teclas fora dos atalhos definidos. |
| 11 | Melhorar apresentação dos agentes de teste | Caixas, nome de agente, equipe, HP, estado e indicador de telemetria antiga; filtros e cores consistentes. |
| 12 | Visão administrativa de todos os participantes | Mapa tático fora do viewport do jogo, usando snapshots autorizados, IDs pseudônimos e filtros por equipe/estado. |
| 13 | Calibração e projeção de mapas | Usar landmarks administrativos, rejeitar RMS/max error acima dos limites e identificar mapas sem calibração. |
| 14 | Workspace de análise anti-cheat | Timeline por tick, eventos de rodada/dano/morte/C4 e candidatos explicáveis com evidências e revisão humana. |
| 15 | Reprodutor de sessões e cenários sintéticos | Reexecutar snapshots/eventos anonimizados e gerar cenários determinísticos de laboratório para avaliar detecções. |
| 16 | Segurança e auditoria | Token por função, HMAC, timestamp, nonce anti-replay, server ID, rotação de segredo e trilha de auditoria. |
| 17 | Scripts de instalação e diagnóstico | Instalar/remover configuração sem tocar no Logitech GSI; validar portas, arquivos, permissões e health checks. |
| 18 | Testes integrados e desempenho | Testes de contrato, autenticação, projeção, reconexão, sessões grandes e renderização; medir FPS/latência/memória. |
| 19 | Empacotar executável e pacote de servidor | EXE Windows x64, pacote do adaptador e ZIP/instalador com hashes SHA-256 e rollback. |
| 20 | Tutorial de implantação e aceite | Guia passo a passo, checklist de servidor privado, configuração, execução, logs, solução de problemas e evidência do teste final. |

## Critérios de aceite finais

1. GSI existente segue funcionando sem mudança no arquivo Logitech.
2. Overlay acompanha agentes de teste em tempo real com atualização estável e indicador de perda/atraso.
3. Nenhum dado vem de memória do cliente; o servidor é a fonte autoritativa.
4. Painel administrativo tem visão de roster/mapa/eventos sem converter isso em wall overlay de participantes humanos ocultos.
5. Desligar o overlay e descarregar o plugin não deixa processo, listener ou configuração órfã.
6. Build e testes CI aprovados antes de gerar o pacote final.
7. Hashes do executável e pacote publicados junto com tutorial e rollback.

## Estado atual
Comandos 1–3 foram registrados nesta branch. O comando 4 começa pela validação e pelos testes do contrato `BotEspSnapshot` v1 já existente, evitando duplicar o fluxo que já alimenta o overlay 0.13.0.
