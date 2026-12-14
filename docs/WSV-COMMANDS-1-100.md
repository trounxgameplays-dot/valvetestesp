# WSV — cadeia de comandos 1 a 100

**Projeto:** ProjectB / WSV  
**Branch de trabalho:** wsv/phase-01-baseline  
**Base verificada nesta revisão:** 8ed9c0a8fa745b6773d6399436997461d89ffa07  
**PR:** #1, draft e não mesclada.  
**Data:** 14/12/2026

## Regras da execução

- Cada comando é uma etapa verificável; só marcar como concluído depois de obter evidência.
- Preservar main, o GSI Logitech (porta 5000), o GSI Project B (5105), o feed ESP (5106; loopback local ou interface privada/VPN com allowlist) e a API (5098).
- A inspeção de client.dll nesta cadeia é estática: cabeçalho PE, arquitetura, seções, imports, exports, versão e hash.
- O overlay permanece externo. O feed de alvos usa bots e jogadores humanos cuja visibilidade seja confirmada pelo servidor nas três regiões do corpo.
- Nenhuma etapa instala código no cliente, altera memória de processo, injeta DLL, instala driver ou envia coordenadas humanas ocluídas.

## Comandos 1–20 — base já auditada

| Nº | Etapa | Estado verificado | Evidência / saída |
|---:|---|---|---|
| 1 | Inventariar a instalação CS2 | Concluído | CSV com 3.340 entradas; instalação compilada, não checkout de fontes. |
| 2 | Identificar GSI e portas | Concluído | Logitech 5000; Project B 5105; feed 5106; API 5098. |
| 3 | Isolar branch WSV | Concluído | Branch dedicada; main preservada. |
| 4 | Validar contrato ESP | Concluído | IDs distintos para bots e players; validação de time, vida e LOS. |
| 5 | Implementar captura de servidor | Concluído no código | Três traces: 78%, 50%, 22% da altura de colisão. |
| 6 | Autenticar receiver local | Concluído no código | Bearer token, loopback e validação de payload. |
| 7 | Projetar caixas 2D | Concluído no código | Projeção de oito cantos e redraw de 33 ms. |
| 8 | Integrar GSI e hotkeys | Concluído no código | Identidade local e atalhos do overlay. |
| 9 | Preservar configuração existente | Concluído no código | Mesclagem com backup; Logitech preservado. |
| 10 | Separar telemetria administrativa | Concluído no código | Feed de overlay separado da API administrativa. |
| 11 | Calibrar mapa | Concluído no código | Referências medidas e limites de erro. |
| 12 | Registrar eventos | Concluído no código | Rodada, dano, morte e C4. |
| 13 | Workspace de revisão | Concluído no código | Evidências explicáveis e revisão manual. |
| 14 | Persistência e assinatura | Concluído no código | SQLite, HMAC, nonce e timestamps. |
| 15 | Criar replay determinístico | Pendente | Cobertura sintética adicional. |
| 16 | Relay para servidor remoto | Pendente | Exige projeto de transporte autenticado e isolado. |
| 17 | Diagnóstico de host Windows | Implementado | Test-WSVEnvironment.ps1; somente leitura salvo opção explícita de launch. |
| 18 | Executar build WSV | Concluído na CI #165 | Build #165 aprovado; runtime no host ainda não provado. |
| 19 | Validar artefato e hashes | Parcial | Hash de artefato CI disponível; hash do conteúdo extraído deve ser novamente calculado. |
| 20 | Aceite operacional | Pendente | Falta sessão E2E no servidor/host de destino. |

## Comandos 21–30 — análise estática do cliente

| Nº | Etapa | Saída obrigatória |
|---:|---|---|
| 21 | Localizar client.dll pelo caminho esperado | Caminho absoluto e tamanho do arquivo. |
| 22 | Validar assinatura DOS/PE | MZ, PE e offsets válidos. |
| 23 | Identificar arquitetura | Machine AMD64/x64 ou divergência reportada. |
| 24 | Ler propriedades do Optional Header | ImageBase, EntryPoint, SizeOfImage, alinhamentos e subsystem. |
| 25 | Listar seções PE | Nome, RVA, tamanho virtual, tamanho bruto e flags. |
| 26 | Listar módulos importados | Nomes das DLLs dependentes, sem resolver endereços em execução. |
| 27 | Enumerar nomes de exports | Lista limitada e indicação de truncamento. |
| 28 | Calcular SHA-256 e versão | Identidade reproduzível do binário examinado. |
| 29 | Comparar inventários de duas builds | Relatório de mudança de tamanho, hash, seções e exports. |
| 30 | Congelar relatório de compatibilidade | JSON sem dados pessoais ou segredos; revisão manual antes de qualquer decisão. |

## Comandos 31–40 — inicialização e distribuição do overlay

| Nº | Etapa | Saída obrigatória |
|---:|---|---|
| 31 | Verificar target framework e RID | net10.0-windows, win-x64 e WPF. |
| 32 | Confirmar dependências publicadas | Manifesto de arquivos do publish. |
| 33 | Validar extração de bibliotecas nativas | Conferir dependências WPF no pacote final. |
| 34 | Executar scripts/Test-ProjectBOverlayLaunch.ps1 em Windows | Processo permanece vivo e cria log de startup; falha retorna ExitCode e últimas linhas do log. |
| 35 | Capturar exceções de startup | Log com tipo, stack trace e código de saída. |
| 36 | Validar diretório de dados | %LOCALAPPDATA%\ProjectB criado sem gravar em Program Files. |
| 37 | Validar encerramento | Timers, listeners e janelas finalizados. |
| 38 | Montar pacote reproduzível | EXE, dependências, scripts e documentação. |
| 39 | Gerar manifest de hashes | SHA-256 por arquivo distribuído. |
| 40 | Testar extração em pasta limpa | Execução sem arquivos remanescentes de versões anteriores. |

## Comandos 41–50 — GSI e receivers

| Nº | Etapa | Saída obrigatória |
|---:|---|---|
| 41 | Testar GSI Project B em 5105 | Payload local aceito e autenticado. |
| 42 | Confirmar preservação do Logitech 5000 | Hash do arquivo antes/depois idêntico. |
| 43 | Validar identificação do observador | SteamID associado sem registrar valor completo no log. |
| 44 | Testar delta updates GSI | Campos inalterados preservados. |
| 45 | Testar token inválido | Requisição rejeitada sem crash. |
| 46 | Testar JSON malformado | HTTP de erro previsível; processo continua ativo. |
| 47 | Testar Bot ESP em 5106 | Snapshot autenticado recebido. |
| 48 | Testar token do feed inválido | Snapshot rejeitado e evento de diagnóstico. |
| 49 | Medir freshness do snapshot | Idade do último pacote e estado stale. |
| 50 | Confirmar isolamento de interfaces | Local: loopback. Remoto: IP privado/VPN específico + IP de origem do servidor autorizado; nenhuma exposição pública. |

## Comandos 51–60 — geometria e dados de entidades

| Nº | Etapa | Saída obrigatória |
|---:|---|---|
| 51 | Validar limites do alvo | Bounds finitos, positivos e dentro dos limites. |
| 52 | Validar câmera e FOV | Pitch, yaw e FOV dentro das faixas permitidas. |
| 53 | Testar projeção à frente da câmera | Caixa projetada com coordenadas finitas. |
| 54 | Testar alvo atrás da câmera | Nenhuma caixa desenhada. |
| 55 | Testar alvo fora da tela | Recorte correto ou descarte. |
| 56 | Testar escala em resoluções diferentes | Coordenadas corretas em 1080p e 1440p. |
| 57 | Testar múltiplos monitores | Virtual screen bounds corretos. |
| 58 | Testar troca de mapa | Snapshot anterior descartado quando incompatível. |
| 59 | Testar respawn e morte | Alvos mortos removidos do feed. |
| 60 | Testar perda de visibilidade | Bot ou humano removido quando uma das três amostras falha no servidor. |

## Comandos 61–70 — desempenho e robustez

| Nº | Etapa | Saída obrigatória |
|---:|---|---|
| 61 | Medir frequência de captura | Intervalo real versus configurado. |
| 62 | Medir tempo de envio | Latência e taxa de sucesso HTTP. |
| 63 | Medir atraso de renderização | Tempo de redraw e freshness. |
| 64 | Testar 1–5 bots | Sem exceções e caixas estáveis. |
| 65 | Testar carga de 10–32 alvos | Uso de CPU/memória documentado. |
| 66 | Testar perda de rede local | Receiver recupera sem reiniciar o overlay. |
| 67 | Testar plugin descarregado | Cancelamento de timers e tarefas assíncronas. |
| 68 | Testar overlay fechado | Porta 5106 liberada. |
| 69 | Repetir sessão por 30 minutos | Sem crescimento contínuo de memória. |
| 70 | Emitir relatório de desempenho | P50/P95 de latência, perda e frames. |

## Comandos 71–80 — segurança e privacidade

| Nº | Etapa | Saída obrigatória |
|---:|---|---|
| 71 | Verificar segredos em arquivos versionados | Nenhum token ou chave real. |
| 72 | Verificar segredos em logs | Tokens e SteamIDs completos ausentes. |
| 73 | Testar autenticação bearer | Token ausente/inválido rejeitado. |
| 74 | Testar replay de assinatura na API | Nonce duplicado rejeitado. |
| 75 | Testar timestamp fora da janela | Requisição rejeitada. |
| 76 | Verificar bind dos listeners | Apenas 127.0.0.1 no modo local. |
| 77 | Verificar escopo dos dados do overlay | Somente bots e humanos confirmados pelo servidor. |
| 78 | Verificar schema version | Payload incompatível rejeitado. |
| 79 | Verificar rotação de credenciais | Segredos antigos invalidados. |
| 80 | Emitir checklist de segurança | Evidências e exceções registradas. |

## Comandos 81–90 — CI, build e release

| Nº | Etapa | Saída obrigatória |
|---:|---|---|
| 81 | Restaurar solução .NET | Restore sem warnings críticos. |
| 82 | Executar smoke tests | Todos os testes aprovados. |
| 83 | Compilar adaptador CS2 | DLL e Contracts gerados. |
| 84 | Publicar API x64 | Executável self-contained. |
| 85 | Publicar Observer x64 | Executável self-contained. |
| 86 | Publicar overlay WPF x64 | Publish e dependências completos. |
| 87 | Validar estrutura do pacote | Todos os arquivos obrigatórios presentes. |
| 88 | Gerar ZIP de distribuição | ZIP íntegro e extraível. |
| 89 | Calcular hashes SHA-256 | EXE, DLLs e ZIP registrados. |
| 90 | Publicar artefato CI | Run concluída com sucesso e retenção configurada. |

## Comandos 91–100 — aceite operacional

| Nº | Etapa | Saída obrigatória |
|---:|---|---|
| 91 | Instalar em pasta limpa | Instalação sem substituir configs de terceiros. |
| 92 | Iniciar overlay | HUD indica estado GSI. |
| 93 | Conectar servidor dedicado de teste | Plugin carregado e config validada. |
| 94 | Confirmar identidade do observador | Correspondência validada sem exposição do SteamID completo. |
| 95 | Testar bots adversários | Caixas acompanham entidades de teste vivas. |
| 96 | Testar humano com linha de visão | Só entra após as três traces confirmarem o pawn. |
| 97 | Testar oclusão | Coordenadas humanas deixam de ser enviadas quando uma amostra é bloqueada. |
| 98 | Testar encerramento total | Plugin, overlay e listeners encerram corretamente. |
| 99 | Recolher logs e hashes | Pacote de evidência sem segredos. |
| 100 | Aprovar ou rejeitar release | Checklist assinado; PR só sai de draft após aceite. |

## Execução imediata desta revisão

1. Usar scripts/Inspect-CS2ClientModule.ps1 para produzir o JSON estático de client.dll.
2. Usar scripts/Test-WSVEnvironment.ps1 para registrar o estado de portas, GSI, processo e plugin.
3. Usar scripts/Test-ProjectBOverlayLaunch.ps1 -ExePath '<caminho do ProjectB-Overlay-0.13.0.exe>' para verificar inicialização no Windows.
4. Executar a build da branch WSV e guardar run ID, conclusão e artefatos.
5. Só então avançar para os comandos 31–40 com teste real do overlay em Windows.

**Não confundir:** build CI aprovada comprova compilação/testes automatizados, não funcionamento end-to-end no host do operador.
