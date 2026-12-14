# WSV — auditoria de entrada e arquitetura

Data da revisão: 14/12/2026

## 1. Arquivos recebidos

### inventario-cs2.csv
- 3.340 registros no CSV (3.339 caminhos sob \`game\` e \`installscript.vdf\`).
- Distribuição mais frequente: 2.092 PNG, 735 VPK e 99 DLL.
- O inventário contém executáveis e bibliotecas compiladas, incluindo \`cs2.exe\`, \`client.dll\`, \`server.dll\` e \`engine2.dll\`.
- Não há projetos ou fontes C/C++/C#/.NET listados: \`.sln\`, \`.csproj\`, \`.vcxproj\`, \`.cpp\`, \`.c\`, \`.h\`, \`.hpp\`, \`.cs\`, \`.pdb\`, \`.map\`, \`.idl\`, \`.lua\`, \`.nut\` e \`.js\`.
- Conclusão: a pasta é uma instalação compilada do jogo; não é um checkout de código-fonte nem um SDK de cliente.

### WSV-source-scan.csv
- O arquivo entregue tem 3 bytes e não contém linhas de dados.
- Isso significa que a busca não encontrou correspondências exportáveis; não prova, isoladamente, que fontes não existam em outro local.

### gsi-logitech-redacted.cfg
- É uma configuração intitulada Logitech Integration.
- O destino configurado é \`http://localhost:5000\`.
- Solicita dados de provider, mapa, rodada, identidade e estado do jogador, armas e estatísticas da partida.
- Não configura o receiver do Project B e não deve ser alterada pelo instalador WSV.
- O arquivo recebido inclui um valor de autenticação em \`key1\`. Este valor não deve ser copiado para commits, logs ou mensagens; trate-o como credencial e faça rotação local quando a janela de entrega permitir.

## 2. Componentes já existentes

| Componente | Porta | Função |
|---|---:|---|
| GSI do Project B | 5105 | Estado e identidade do jogador local |
| Bot ESP receiver | 5106 | Recebe snapshots autenticados; loopback local ou IPv4 privado/VPN com allowlist de origem |
| Project B Telemetry API | 5098 | Armazena/expõe telemetria administrativa e eventos |

O Logitech GSI em 5000 é externo e separado. Não modificar o respetivo arquivo.

## 3. Código existente relevante

- \`GsiHttpReceiver\`: receiver HTTP local de GSI.
- \`BotEspHttpReceiver\`: receiver autenticado do feed de teste.
- \`BotEspSnapshot\`: contrato separado para bots (\`bot-slot:\`) e jogadores humanos visíveis (\`player-slot:\`), com confirmação server-side de linha de visão obrigatória para alvos humanos.
- \`BotEspOverlayWindow\`: janela WPF transparente/click-through, projeção dos volumes 3D em caixas 2D e atualização do desenho.
- \`ProjectBObserverPlugin\`: adaptador de servidor com captura periódica e envio autenticado.
- O feed administrativo geral e o Bot ESP são canais distintos; manter essa separação.

## 4. Decisão para o WSV

1. Preservar a configuração Logitech e o GSI funcional.
2. Não executar mudanças de Registro ou permissões globais sem necessidade comprovada.
3. Manter o overlay de teste ligado a bots e jogadores humanos somente quando o servidor confirmar linha de visão para o observador.
4. Para rede remota, usar somente IP privado/VPN específico, allowlist do IP de origem do servidor e túnel criptografado; nunca abrir o receiver à internet.
4. Manter a telemetria administrativa dos participantes em canal próprio; não enviar coordenadas de jogadores humanos ocultos ao overlay de jogo.
5. Alimentar o overlay por telemetria autenticada, não por leitura/injeção no processo do cliente.
6. Registrar métricas de frescor, atraso, perda de pacotes, reconexão e validade do mapa.
7. Não publicar tokens, segredos, SteamIDs crus ou dados pessoais no GitHub.

## 5. Critério de aceite desta auditoria

A auditoria é considerada concluída quando:
- o GSI de terceiros continua intocado;
- as portas 5105, 5106 e 5098 continuam sem conflito;
- o overlay recebe apenas o contrato esperado;
- o estado de telemetria administrativa permanece separado da visualização de agentes de teste;
- os logs não contêm credenciais.
