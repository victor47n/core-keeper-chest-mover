# Chest Mover

Mod de script para Core Keeper **1.3.1**: passa tudo de um baú para outro sem esvaziar à mão. Serve para mudar
baú de lugar ou reorganizar a base: marque o baú que sai, marque o baú que entra, e os itens passam.

Versão 1.0.1. Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3859324156 · mod.io: https://mod.io/g/corekeeper/m/chest-mover

## Como usar

1. Chegue perto do baú que vai ser esvaziado e aperte **J**. Aparece uma **seta laranja para cima** em cima dele ("sai").
2. Chegue perto do baú que vai receber os itens e aperte **J** de novo. Aparece uma **seta verde para baixo** ("entra") e os itens passam na hora.
3. As marcas somem quando termina; o baú que recebeu os itens fica com o contorno verde e a seta por 0,5 s, para confirmar para onde foi. Uma mensagem diz quantas pilhas passaram.

Não precisa do mouse: o **J** pega o baú sob o cursor (até 1,5 bloco de distância) ou, se não houver, o baú **mais perto do
personagem** (até 6 blocos). No segundo passo, o baú já marcado é ignorado, então dá para ficar entre os dois baús e apertar J duas vezes. Depois de marcar o primeiro baú, uma **seta branca** mostra qual baú o J vai pegar como destino (só baús que a transferência alcança). Os dois baús marcados ganham um **contorno colorido** (laranja = sai, verde = entra).

- **J** com o cursor em cima do baú já marcado, ou **Backspace**, desfaz a marcação.
- Nada cai no chão: o que não couber fica no baú de origem, com aviso.
- Cada item vai para o **mesmo espaço** no baú novo quando esse espaço está livre (opção "Manter os itens no mesmo lugar").
- **Solo ou host de co-op (modo host, padrão):** os baús podem estar longe um do outro. Testado: 86 blocos funcionou; a 110 o baú de origem não estava carregado no servidor e o mod avisa (o jogo só mantém carregados os baús perto de algum jogador; o limite exato fica entre 86 e 110). Marque o primeiro de perto, ande até o segundo e marque.
- **Convidado em mundo de outra pessoa (modo client):** os dois baús precisam estar **perto de você** (uns 20 blocos para os lados e 13 para cima/baixo): é a área que o jogo manda para o seu computador. Se o primeiro baú ficou longe, aparece um aviso e a marcação dele continua: chegue mais perto e marque o segundo de novo.
- Durante a passagem (menos de 1 s para um baú cheio) o personagem fica parado: o jogo manda um pedido por vez.

## Configuração

No jogo: **Opções > Interface > Chest Mover** (tecla de marcar, tecla de desmarcar, manter no mesmo lugar, registro para depuração).

Um arquivo por opção em `mods/ChestMover/` na pasta de saves do Core Keeper
(em geral `%USERPROFILE%\AppData\LocalLow\Pugstorm\Core Keeper\Steam\<seu id>\`), relidos a cada 5 s.

| Arquivo `cfg-<campo>.json` | Padrão | O que faz |
|---|---|---|
| `markKey` | J | Marca o baú sob o cursor: primeiro o que sai, depois o que entra (nome `KeyCode` do Unity, `None` desliga). |
| `cancelKey` | Backspace | Desfaz a marcação. |
| `keepSlots` | true | Cada item vai para o mesmo espaço no baú novo, se estiver livre. |
| `hostMode` | true | Move os itens no servidor do próprio jogo (solo ou host), com alcance de uns 90 blocos. `false` = sempre o modo client (uns 20 blocos). Se o modo host falhar, o mod tenta o client sozinho. |
| `debugLogging` | false | Escreve no `Player.log` cada marcação, cada passada e o resultado. |

## Quem precisa do mod

Só quem marca os baús (`requiredOn: 0`). O mod manda ao host os mesmos pedidos que a janela do baú manda quando você
arrasta um item, então funciona em qualquer mundo, com ou sem o mod no host. Visitante (modo convidado) não pode mexer
em itens: nada passa, e aparece um aviso.

## Teste no jogo (passo a passo)

Antes: feche o jogo, rode o build e instale (ver Desenvolvimento). No `Player.log` deve aparecer
`[ChestMover] Loaded v1.0.0` e nenhuma linha "failed code security verification". Confira também que o jogo aceitou a
versão com 3 números (`1.0.0`): primeira vez que um mod nosso usa esse formato.

1. **Menu**: Opções > Interface > Chest Mover. Ligue "Registro para depuração". Troque a tecla de marcar para outra e
   volte para J (confere o seletor de tecla).
2. **Básico**: dois baús lado a lado, o primeiro com uns 10 itens espalhados em espaços diferentes, o segundo vazio.
   J no primeiro (seta laranja), J no segundo (seta verde). Esperado: tudo passa, **cada item no mesmo espaço**, setas
   somem, mensagem "N pilhas passaram".
3. **Desfazer**: J num baú, J no mesmo baú → "marcação desfeita". J num baú, Backspace → idem.
4. **Sem baú por perto**: J longe de qualquer baú (mais de 6 blocos e cursor no chão) → "nenhum baú por perto". Com a seta
   branca: ela segue o cursor quando está perto de um baú e, senão, o baú mais perto do personagem.
5. **Destino cheio**: segundo baú quase cheio de itens diferentes. Esperado: passa o que cabe, o resto **fica no
   primeiro baú** (nada no chão), mensagem "N pilhas não couberam".
6. **Pilhas que juntam**: 500 de cobre no primeiro, 9800 de cobre no segundo. Esperado: o segundo vai a 9999 e o
   resto (301) fica no primeiro (ou vai para outro espaço livre do segundo, se houver).
7. **Baús de tamanhos diferentes**: baú grande (cheio) → baú pequeno, e baú pequeno → baú grande.
8. **Distância**: marque um baú, ande uns 40 blocos e marque outro → aviso "o primeiro baú está longe demais"; a seta
   laranja continua. Volte para perto e marque o segundo → passa.
9. **Itens especiais**: pet, comida cozida, item com nome: conferir que passam iguais (nome, talentos).
10. **Multijogador** (se der): como cliente num host **sem** o mod, repetir o passo 2. E como visitante sem permissão:
    aviso "nada passou".

Em cada passo, o `Player.log` (com o registro ligado) mostra as linhas `[ChestMover] Pass 1: ...` e `Done: ...`.

## Desenvolvimento

- Código: `mod/Scripts/ChestMoverMod.cs`. O menu (`ModOptionsMenu.cs`) é cópia de `shared/`: não edite aqui, rode
  `powershell -File tools/sync-shared.ps1` na raiz.
- Checagem (compila contra as DLLs do jogo e aplica as regras de segurança do carregador):

```powershell
dotnet build core-keeper-chest-mover/tools/Check.csproj
```

- Instalação local: copiar o conteúdo de `mod/` para
  `C:\Program Files (x86)\Steam\steamapps\common\Core Keeper\CoreKeeper_Data\StreamingAssets\Mods\ChestMover\`.

### Como funciona

- Marcação: com a tecla, o mod pega o `Chest` (MonoBehaviour do jogo) mais perto do cursor
  (`Manager.ui.mouse.GetMouseGameViewPosition`, até 1 bloco). O baú fica guardado pela posição (bloco) + id do objeto,
  além da entidade: a entidade do cliente é recriada quando o baú sai e volta da área do jogador.
- Transferência: um `UIInputAction.InventoryChange` com `Create.MoveAmount(origem, slot, destino, dica, fim, tudo,
  destroyExisting: false)` por espaço ocupado, via `player.QueueInputAction`, como a janela do baú faz
  (`InventoryHandler.TryMoveTo`). O jogo envia um por tick; o host executa no `InventoryUpdateSystem`, sem conferir
  distância.
- Por que `MoveAmount`: `InventoryUtility.TryMove` só move para um espaço que aceita o item (vazio, ou o mesmo item
  empilhável abaixo de 9999, respeitando as regras de espaço) e devolve `false` sem mexer em nada quando não acha.
  `MoveOrDropItem`/`MoveOrDropAmount`/`MoveOrDropItems` jogam o resto no chão; `MoveInventory` pode aumentar a lista de
  espaços do destino. Nenhum dos três é usado.
- Posição: a dica de espaço é o próprio índice do item. Os pedidos cujo espaço no destino está livre vão primeiro, para
  os outros (que vão ao primeiro espaço livre) não ocuparem o lugar deles.
- Passadas: quando a fila do jogo esvazia, o mod espera 0,6 s pela resposta do host, lê o baú de origem de novo e manda
  outra passada para o que sobrou (pilha que só juntou em parte, por exemplo). Para quando o baú esvazia, quando uma
  passada não mudou nada ou depois de 4 passadas.
- Limite de distância: o cliente só recebe os baús perto da câmera (`SetGhostRelevancySetSystem`: meia tela 15×8 + 6 de
  folga). É o mesmo limite do Transfer Chest.

### Modo host (solo e host de co-op)

Quando o jogo roda o servidor no mesmo processo (solo, ou você hospeda), `ChestMoverServerSystem` (`ChestMoverHost.cs`) roda no mundo do servidor, no grupo do `InventoryUpdateSystem`, logo depois dele. O cliente manda o pedido (posição + id dos dois baús) por variáveis estáticas, pois os dois mundos estão no mesmo processo. O sistema acha os baús pela posição e id e chama `InventoryUtility.MoveAmount` (a função pública que o jogo usa para o mesmo pedido), até 4 passadas. Tudo acontece em um tick, e o resultado volta por estática. Convidado em mundo de outra pessoa não tem servidor aqui e usa o modo client. Um convidado que usa o mod com o host também com o mod (pedido pelo rede) **não** está feito.

### Ideia antiga: host remoto (não feito)

Modo no host para baú de origem longe (até ~300 blocos de algum jogador; mais com uma entidade `KeepAreaLoadedCD`):
o cliente avisa o host com um `InventoryChangeData` sentinela que o jogo sem mod ignora, e um sistema do host, antes do
`InventoryUpdateSystem`, lê e retira esse pedido do `InventoryChangeBuffer` e move os itens com `InventoryUtility`.
O código já guarda os baús por bloco + id (`ChestRef`), o que serve para achá-los no mundo do servidor, e tem o
`TransferMode` para escolher o modo. Análise completa em `MOD-TRACKER.md`, seção "Mudar baú de lugar sem esvaziar".
