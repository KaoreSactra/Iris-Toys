# Iris Toys

Utilitários pequenos para o Windows num app só, na bandeja: apenas as funções do PowerToys que fazem falta.

## Abrir

- **Clique no ícone da bandeja** ou **Win+Shift+I**: seletor rápido (teclas 1 a 5: cor, régua, zonas, renomear, central).
- **Central** (abrir o app de novo, ou pelo menu da bandeja): um cartão por ferramenta, troca de layout, cores recentes e início com o Windows.

## Funções

### Zonas

Arraste uma janela pela barra de título segurando **Shift** e solte sobre uma zona. Soltar o Shift ou apertar Esc cancela.

O editor de layouts abre pela central ou pelo seletor rápido. Nele, as zonas podem se sobrepor (a janela vai para a menor sob o mouse), ser movidas e redimensionadas pelas alças, grudando nas bordas (Alt solta). Há desfazer (Ctrl+Z / Ctrl+Y), duplicar (Ctrl+D), Delete, setas, Tab para trocar de zona e campos com posição e tamanho em %. O submenu **Zonas** troca o layout e pausa a função.

Limites: janelas abertas como administrador não são encaixadas, janelas de tamanho fixo são ignoradas e o mesmo layout vale para todos os monitores.

### Seletor de cores

**Win+Shift+C** abre uma lupa que segue o mouse. O clique (ou Enter) escolhe a cor e abre a janela de cores; as setas andam um pixel.

Na janela dá para copiar em HEX, RGB, HSL, HSV ou CMYK, ver tons e combinações, voltar a cores do histórico e montar paletas com nome, que podem ser copiadas como variáveis CSS. O submenu da bandeja abre a janela sem escolher cor e define o formato principal. Tudo fica em `%APPDATA%\IrisToys\colors.json`.

### Régua de tela

**Win+Ctrl+Shift+M** mede em pixels, com uma lupa junto do mouse.

- Sem arrastar, mede até as bordas em volta do mouse (cruz, horizontal ou vertical; teclas 1, 2 e 3 ou a barra de cima). A roda ajusta a tolerância de cor.
- Arrastar mede um retângulo.
- Clicar ou soltar o arraste fixa a medida na tela e a copia. Backspace tira a última, Delete limpa e Ctrl+C copia todas.
- As setas andam um pixel.

O seletor e a régua trabalham sobre uma foto do monitor onde o mouse está; Esc ou botão direito saem.

### Iris Rename

Renomeia vários arquivos e pastas de uma vez, com prévia. Para abrir com a seleção do Explorer:

- **Win+Ctrl+Shift+R** (ou o seletor rápido) com a janela do Explorer na frente; na área de trabalho, use o menu.
- **Botão direito > Renomear com Iris Rename**, ligado na primeira abertura do app (a chave "No menu do Explorer" fica na central). Entra no menu novo do Windows 11 se o Modo de desenvolvedor do Windows estiver ligado, porque o pacote do item não é assinado; sem ele, fica em "Mostrar mais opções" (Shift+F10). Se não aparecer, ligue "Iris Toys" em Personalizar menu > Extensões de aplicativo. Desligue a opção antes de apagar o app.
- Arrastando para a janela.

Busca texto ou expressão regular (grupos como `$1`), no nome, na extensão ou nos dois, e muda maiúsculas. Em "Trocar por", `{n}` numera, `{n:001}` numera a partir de 001 e `{data}` põe a data de modificação. Busca vazia troca o nome inteiro. O conteúdo das pastas só entra se for ligado (até 20.000 itens).

Nomes inválidos ou repetidos bloqueiam o botão. Se um item falhar, os outros voltam ao nome antigo. **Desfazer** vale para a última vez, até fechar o app; o Ctrl+Z do Explorer não desfaz.

## Rodar e instalar

Requer o SDK do .NET 10.

```powershell
dotnet run --project src/IrisToys
```

```powershell
./scripts/install.ps1
```

Instala em `%LOCALAPPDATA%\Programs\IrisToys`, cria o atalho no Menu Iniciar e liga o início com o Windows (use `-NoStartup` para não ligar). As configurações das zonas ficam em `%APPDATA%\IrisToys\zones.json`.

## Atualizar

O app consulta o [último release](https://github.com/KaoreSactra/Iris-Toys/releases/latest) pouco depois de abrir e uma vez por dia. Se houver versão nova, avisa; o botão na central (ou o item no menu da bandeja) baixa, confere o SHA-256, troca o executável e reabre o app. A variante (leve ou completa) é mantida. No `dotnet run` a atualização fica desligada.

Para uma versão nova chegar aos instalados:

1. Suba o `<Version>` em `src/IrisToys/IrisToys.csproj`; a tag do release tem de ser a mesma, com `v` na frente (ex.: `v0.3.0`).
2. Gere os dois executáveis:

```powershell
dotnet publish src/IrisToys -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish/leve
dotnet publish src/IrisToys -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish/completo
```

3. Anexe ao release com estes nomes exatos: `IrisToys.exe` (leve) e `IrisToys-completo.exe` (completo, renomeado).

## Estrutura

Cada função fica na própria pasta em `src/IrisToys` (`Zones/`, `Colors/`, `Ruler/`, `Rename/`; `Capture/` é a base do seletor de cores e da régua e `Hub/` é a central, o seletor rápido e o menu). `src/IrisMenu` é a DLL (C++) do menu novo do Windows 11, já compilada no repositório e embutida no exe; `scripts/build-menu.ps1` a refaz. `App.xaml.cs` cuida da bandeja e liga as funções; `Updater.cs` busca e instala as versões novas.

## Licença

Código sob a [licença MIT](LICENSE). A fonte Marcellus é distribuída sob a [SIL Open Font License](src/IrisToys/Assets/Fonts/OFL.txt).
