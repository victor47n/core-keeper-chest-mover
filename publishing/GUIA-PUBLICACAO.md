# Publicando o Chest Mover

Primeira publicação: versão 1.0.0, jogo 1.3.1. Código-fonte: https://github.com/victor47n/core-keeper-chest-mover
Steam Workshop: público (item 3859324156), versão 1.0.1. mod.io: público, https://mod.io/g/corekeeper/m/chest-mover (ID 6607752), versão 1.0.1.

## 0. Antes de tudo: testar no jogo
Testado em 19/12/2026 no jogo 1.3.1 (solo, modo host e menu de opções). Repita depois de cada mudança no código.

1. Rode `dotnet build tools/Check.csproj` (compila contra as DLLs do jogo e roda a checagem de segurança). Precisa da pasta `tools/ModSecurityCheck` do repositório principal (`..\tools\ModSecurityCheck`).
2. Copie `mod/` para `CoreKeeper_Data\StreamingAssets\Mods\ChestMover` e abra o jogo. Desinscreva-se do item da Steam antes, para não rodar duas cópias.
3. No `Player.log` deve aparecer `[ChestMover] Loaded v1.0.0`, "has passed code security verification" e, no solo, `Host mode ready in the local server world`.
4. Roteiro de teste no `README.md`.

## Arquivos
| Arquivo | Para quê |
|---|---|
| `mod/` | Conteúdo do mod enviado para a Steam |
| `publishing/cover.jpg` | Capa enviada: 1280×720, abaixo de 1 MB. **Ainda não existe**: gere com o `PROMPT-CAPA.md` |
| `publishing/cover-source.jpg` | Original do Gemini (não é enviado nem commitado) |
| `publishing/PROMPT-CAPA.md` | Prompt usado para gerar a capa |
| `publishing/upload-config.json` | Campos da Steam (descrição em inglês), lidos pelo PugModUploader |
| `publishing/description-pt-BR.txt` | Descrição em português, enviada como tradução da Steam |
| `publishing/change-note.txt`, `change-note-pt-BR.txt` | Nota de atualização da versão (texto simples, sem BBCode), em inglês e português |

---

## Steam Workshop
| Campo | Valor |
|---|---|
| Title | `Chest Mover` |
| Description | a do `upload-config.json`, já formatada para a Steam |
| Preview | `publishing/cover.jpg` |
| Tags | `Script`, `Quality of Life`, `1.3.1` |
| Visibility | `Friends Only` (com espaço, assim mesmo: o PugModUploader só entende `Public`, `Friends Only` e `Private`; qualquer outro texto vira Private). Mude para `Public` depois de testar a versão baixada com os amigos |

### Passo a passo
1. Deixe a Steam aberta e logada na conta que tem Core Keeper.
2. `PugModUploader.exe` e `steam_api64.dll` já estão em `C:\dev\core-keeper-mod\PugModUploader`.
3. Gere `publishing/cover.jpg` (ver `PROMPT-CAPA.md`).
4. Na pasta do mod (`core-keeper-chest-mover`), rode:
   ```powershell
   .\tools\upload-steam.ps1 -UploaderDir "C:\dev\core-keeper-mod\PugModUploader"
   ```
5. Se der certo, aparece `SUCCESS_FILE_ID:<número>`. Guarde o número e troque `"FileId": 0` por ele no `upload-config.json`. Sem isso, o próximo envio cria um item novo.
6. Abra a página do item, aceite o acordo do Workshop se pedir, inscreva-se, abra o jogo e teste (apague antes a pasta local `Mods\ChestMover`). Mande o link para os amigos.
7. Funcionando, mude `"Visibility"` para `"Public"` e envie de novo. Coloque o link da Steam no README.

Não redirecione a saída do uploader com `2>&1`: o PowerShell 5 trata a primeira linha dele no stderr como erro e para o script.

**Nota de atualização:** no primeiro envio o script não manda a nota (o `FileId` ainda é 0). Depois de gravar o `FileId`, na raiz `C:\dev\core-keeper-mod`:
```powershell
dotnet run --project tools/SteamWorkshopTranslate -- <FileId> note core-keeper-chest-mover/publishing/change-note.txt
```
Confira em `https://steamcommunity.com/sharedfiles/filedetails/changelog/<FileId>`. Se a entrada estiver vazia, preencha pela página: "Editar" na entrada, um idioma por vez (Inglês com `change-note.txt`, Português (Brasil) com `change-note-pt-BR.txt`).

**Descrição em português (tradução da Steam):** com a Steam aberta, na raiz `C:\dev\core-keeper-mod`:
```powershell
dotnet run --project tools/SteamWorkshopTranslate -- <FileId> brazilian "Chest Mover - Passe os itens de um baú para outro" core-keeper-chest-mover/publishing/description-pt-BR.txt
```
Ao mudar a descrição em inglês, atualize também o `description-pt-BR.txt` (em português natural, não tradução literal) e rode o comando de novo.

---

## mod.io
Endereço: https://mod.io/g/corekeeper/m/add. Os campos de texto do formulário só registram o que foi digitado depois de uma
tecla real (por exemplo `End`); por automação, o campo "Mod name" não foi aceito. O mod foi criado à mão, colando os textos abaixo.
Atualização de versão: Admin > Files do mod (https://mod.io/g/corekeeper/m/chest-mover/admin/settings).

### Passo 1: Mod profile
| Campo | Valor |
|---|---|
| Mod name | `Chest Mover` |
| Mod listing image | `publishing/cover.jpg` (corte 16:9 sem cortar nada) |
| Homepage | `https://github.com/victor47n/core-keeper-chest-mover` |
| Profile URL | `https://mod.io/g/corekeeper/m/chest-mover` |
| Game Version | **1.3.1** |
| Type | **Quality of Life** |
| Application Type | **Client** apenas, sem Server (só quem marca os baús precisa do mod) |
| Access Type | **Script** (não use "Elevated Access") |
| Mod visibility | **Public** |

**Summary** (máximo 250 caracteres, cole como está):

```
Transfer everything from one chest to another in one go. Mark the chest the items leave, mark the chest they go to, and every item moves. No mouse needed, nothing is dropped, and far-apart chests work solo or as host.
```

**Description:** no editor, clique no botão `<>` (Source code) e cole o HTML do arquivo
`publishing/description-modio.html`. Ele traz os títulos (Features, How to use, Who needs the mod, Configuration,
Compatibility, Source code) já formatados.

### Passo 4: Upload file(s)
| Campo | Valor |
|---|---|
| Arquivo | `dist/ChestMover-1.0.1.zip`, gerado por `.\tools\build-modio-zip.ps1` (o `ModManifest.json` fica na raiz do zip) |
| Version | `1.0.1` |
| Changelog | o conteúdo de `publishing/change-note.txt` |

---

## A cada atualização do jogo ou do mod
1. Teste o mod na versão nova do jogo.
2. Tag da versão nova: em `Tags` no `upload-config.json` e reenvie.
3. Mudou o código: aumente `version` no `mod/ModManifest.json` e o `MOD_VERSION` do `ChestMoverMod.cs` (regra de versão no `CLAUDE.md` da raiz), escreva a versão no `CHANGELOG.md` e nas notas (`change-note*.txt`), envie e dê push no GitHub.
