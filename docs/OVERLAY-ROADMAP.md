# Project B — GSI HUD + ESP de servidor (versão 0.14.0)

## Arquitetura

O Project B possui dois canais separados:

- HUD local: recebe o Game State Integration do CS2 em 127.0.0.1:5105.
- Feed ESP: o plugin CounterStrikeSharp do servidor dedicado envia snapshots autenticados ao overlay por TCP 5106.

O feed contém bots adversários vivos e jogadores humanos adversários vivos somente quando o servidor confirma linha de visão ao próprio alvo em três regiões do corpo (cabeça, tronco e parte inferior). Bots usam EnemyBots; humanos visíveis usam VisibleEnemyPlayers. O contrato rejeita alvos sem LineOfSightConfirmed=true.

## Conexão

A versão 0.14.0 oferece dois modos:

1. Local: receiver vinculado a 127.0.0.1:5106; dedicado e overlay na mesma máquina.
2. Remoto restrito: receiver vinculado a um IPv4 privado/VPN específico do PC do overlay e allowlist de um único IPv4 privado/VPN do servidor. O plugin envia ao endpoint do overlay gravado em bot-esp-server-config.json.

O transporte remoto ainda usa HTTP com bearer token e não possui TLS próprio. Por isso, só deve ser utilizado dentro de VPN privada criptografada ou de uma rede de laboratório isolada. Não usar IP público, encaminhamento de porta no roteador ou exposição na internet. Relay multi-servidor ainda não faz parte desta versão.

## Interface

A janela principal 0.14.0 traz dashboard moderno para GSI, saúde, armadura, placar, dinheiro, K/D/A, arma/munição e painel de conexão do servidor. O painel mostra estado do receiver e do último feed recebido; snapshots antigos são marcados como desatualizados.

## Instalação

O adaptador é um plugin de servidor dedicado CounterStrikeSharp, não um componente para a pasta do cliente CS2. O instalador guiado seleciona o JSON gerado pelo overlay, a pasta plugins do servidor e o arquivo ProjectBObserver.json, preservando os demais campos e criando backup.

A partida local comum com bots não fornece feed do adaptador. O teste exige uma instância dedicada com CounterStrikeSharp.

## Limites de validação

A CI valida compilação, contratos, filtros de linha de visão, endereços privados/VPN e sintaxe dos scripts. Ela não inicia um servidor CS2 nem confirma o comportamento do plugin no host do operador. O aceite final exige uma sessão de teste autorizada.
