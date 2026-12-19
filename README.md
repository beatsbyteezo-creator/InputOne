<div align="center">

<img src="Assets/InputOne-Mark.png" width="88" alt="InputOne">

# InputOne

### Seu controle, do seu jeito.

Diagnóstico e emulação de controle para Windows, com foco em DualShock 4 e uma interface feita para jogar sem complicação.

![Windows 10 e 11](https://img.shields.io/badge/Windows-10%20%7C%2011-58E0BC?style=flat-square)
![Plataforma](https://img.shields.io/badge/plataforma-x64-9B7CFF?style=flat-square)
![Versão](https://img.shields.io/badge/vers%C3%A3o-0.1.2-58E0BC?style=flat-square)

</div>

---

## O que ele faz

- Lê botões, gatilhos, direcional e analógicos do **DualShock 4**.
- Cria um controle **Xbox 360 virtual** para jogos que esperam XInput.
- Configura o HidHide para evitar que o jogo receba o controle físico e o virtual ao mesmo tempo.
- Permite remapear botões, exibe arte do controle conectado e mostra os eixos em tempo real.
- Pausa a emulação do DualShock 4 enquanto o Steam está aberto, para deixar o Steam cuidar dele.
- Detecta o DualShock 4 em segundo plano, inicia o InputOne na bandeja ao conectar e fecha o monitor ao desconectar, sem cobrir jogos ou roubar foco.
- Detecta outros controles para leitura direta. A emulação InputOne desses modelos ainda não está disponível.
- Verifica atualizações em segundo plano e permite baixar, instalar e reiniciar pelo próprio app.

> **Compatibilidade atual:** a emulação foi implementada e testada com DualShock 4. As imagens de DualSense e Xbox são apenas identificação visual; não indicam suporte de emulação equivalente.

## Prévia dos controles

<div align="center">

| DualShock 4 | DualSense | Xbox |
|:---:|:---:|:---:|
| <img src="Assets/Controllers/dualshock4.png" width="220" alt="Ilustração DualShock 4"> | <img src="Assets/Controllers/dualsense.png" width="220" alt="Ilustração DualSense"> | <img src="Assets/Controllers/xbox.png" width="220" alt="Ilustração Xbox"> |

</div>

## Instalar

1. Baixe `InputOne-Setup.exe` na área **Releases**.
2. Abra o instalador. Ele explica cada etapa e oferece os drivers necessários para a emulação.
3. Aceite a solicitação do Windows para instalar os drivers Nefarius. Eles são componentes do sistema e pedem permissão de administrador.
4. Com a detecção automática selecionada, conecte o DualShock 4. O InputOne inicia na bandeja, acrescenta ao HidHide somente o controle conectado e o próprio InputOne, e fecha quando o controle desconecta. Abra **InputOne → Abrir monitor** pelo ícone da bandeja quando quiser ver os eixos.
5. Se o status disser que o HidHide está desativado, abra o **HidHide Configuration Client**, marque **Enable device hiding** e reabra o app.
6. Pressione um botão para confirmar a leitura e confira se o status mostra o controle Xbox virtual ativo. Se o Windows pedir reinicialização, reinicie antes de jogar.

O instalador configura a detecção automática com o Windows por padrão. O monitor de conexão fica oculto; ao conectar o DualShock 4, o InputOne inicia na bandeja e começa a emular. Ao desconectar, o InputOne fecha. Desmarque essa opção no instalador para desativar a detecção automática.

> **Aviso:** o instalador ainda não tem certificado de assinatura de código. O Windows pode mostrar uma mensagem de editor não reconhecido ao abri-lo.

### Requisitos

- Windows 10 ou 11, 64 bits.
- DualShock 4 via USB ou Bluetooth para emulação.
- ViGEmBus e HidHide, instalados pelo assistente quando selecionados.
- Conexão com a internet para baixar o instalador e, quando necessário, obter os componentes oficiais de driver.

O HidHide oculta instâncias específicas do controle e autoriza o InputOne a lê-las. O InputOne só acrescenta as entradas necessárias à configuração existente; na desinstalação, remove apenas as entradas que ele próprio criou. Os drivers ficam instalados porque outros programas podem depender deles.

## Steam e outros launchers

Quando o Steam está aberto, o InputOne suspende a emulação do DualShock 4 e permite que o Steam receba o controle físico diretamente. Feche o Steam para voltar à emulação do InputOne em jogos de outros launchers, como a Epic.

## Desenvolvimento

```powershell
dotnet build InputOne.csproj -c Release
dotnet publish InputOne.csproj -c Release -r win-x64 --self-contained true
```

O aplicativo usa .NET 8, WPF, HidSharp, Nefarius HidHide e Nefarius ViGEm.Client. Consulte [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) e [`Assets/Creditos.md`](Assets/Creditos.md) para os créditos e licenças de dependências e imagens.

## Reportar um problema

Abra uma issue com a versão do Windows, modelo e conexão do controle (USB/Bluetooth), launcher usado e o que aparece no status do InputOne. Não anexe identificadores HID, relatórios de diagnóstico com dados pessoais ou arquivos do Registro.

## Estado do projeto

O InputOne 0.1.2 é a versão estável para emulação de DualShock 4. O build e o empacotamento do instalador são validados pelo GitHub Actions; a instalação em um Windows limpo ainda precisa de validação independente. DualSense e Xbox aparecem para identificação, mas ainda não têm emulação InputOne.

<div align="center">

Feito para jogar com menos atrito. 🎮

</div>
