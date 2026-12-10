# MagnifyTBR

Lupa personalizada em tela cheia para **Windows 10/11 (x64)** construída em **C# / .NET 10 (WPF)** utilizando a **Windows Magnification API** (`Magnification.dll`).

## Recursos

- **Ampliação em tela cheia (~60 FPS):** zoom suave com incremento e limite máximo configuráveis e suavização de bitmap.
- **Modos de acompanhamento do cursor:**
  - **Bordas (`EdgePush`):** move a tela suavemente ao encostar nas margens configuráveis (com `UIAccess` / `MagSetInputTransform` para cliques precisos).
  - **Centralizado (`Centered`):** mantém o ponteiro sempre no centro da tela.
  - **Proporcional (`Proportional`):** mapeamento exato 1:1 entre o ponteiro e a coordenada do clique (funciona mesmo sem `UIAccess`).
- **Acompanhamento inteligente de teclado e texto:** segue foco de controles via **UI Automation** e cursor de texto (`GetGUIThreadInfo` / `TextPattern`) ao digitar, sem interferir no uso do mouse.
- **Filtros de cor em tempo real (matriz 5×5 `MAGCOLOREFFECT`):**
  - Predefinições: *Normal*, *Cores Invertidas*, *Escala de Cinza*, *Cinza Invertido*, *Daltonismo (Protanopia / Deuteranopia / Tritanopia)*, *Modo Noturno (Âmbar)* e *Alto Contraste Quente*.
  - Ajustes finos de **Brilho** e **Contraste** combinados com qualquer filtro.
- **Atalhos globais personalizáveis + roda do mouse:** zoom com `Modificador + Scroll` (bloqueando a rolagem acidental da janela) e gravação de atalhos direto na interface.
- **Interface minimalista em modo escuro e bandeja do sistema (tray):** indicador discreto flutuante (OSD click-through), menu rápido na bandeja e configurações salvas automaticamente em `%AppData%\MagnifyTBR\settings.json`.

## Atalhos padrão

| Ação | Atalho |
| --- | --- |
| Zoom com roda do mouse | `Ctrl + Alt + Scroll` *(configurável)* |
| Aumentar / diminuir zoom | `Ctrl + Alt + +` / `Ctrl + Alt + -` |
| Resetar zoom (100%) | `Ctrl + Alt + 0` |
| Ligar / desligar filtro de cor | `Ctrl + Alt + I` |
| Pausar / retomar lupa | `Ctrl + Alt + P` |
| Mostrar / ocultar configurações | `Ctrl + Alt + M` |

## Instalação

Baixe o instalador `MagnifyTBR-Setup-1.0.1.exe` (ou a versão mais recente) na aba **Releases** e execute-o no Windows 10/11 (64-bit).

O instalador é autocontido (não exige instalação prévia do .NET), instala em `C:\Program Files\MagnifyTBR\`, configura o certificado público local para habilitar `UIAccess` (`MagSetInputTransform`) e registra o desinstalador em *Configurações → Aplicativos Instalados*.

## Compilar a partir do código-fonte

### Requisitos
- Windows 10/11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) *(para gerar o instalador `.exe`)*

### Build rápido (sem UIAccess)
```powershell
dotnet build MagnifyTBR.csproj -c Release
```

### Gerar o instalador assinado (`dist\MagnifyTBR-Setup-1.0.0.exe`)
```powershell
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
```
