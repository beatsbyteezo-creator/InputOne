# Instalação e primeiros passos

O `InputOne-Setup.exe` instala o app e pode abrir os instaladores oficiais do ViGEmBus e do HidHide. Ambos são drivers, por isso o Windows solicita autorização de administrador.

## Emulação do DualShock 4

1. Mantenha selecionados ViGEmBus e HidHide no assistente. Se já tiver um deles instalado, pode desmarcar essa etapa.
2. Conclua os instaladores de driver e abra o InputOne.
3. Conecte o DualShock 4 por USB ou Bluetooth. O InputOne autoriza seu próprio executável no HidHide e esconde apenas a instância física conectada.
4. Se o status indicar `HidHide desativado`, abra **HidHide Configuration Client**, marque **Enable device hiding** e reabra o InputOne. Essa opção é global no HidHide; confira suas outras regras antes de ativá-la.
5. Quando aparecer `Xbox 360 virtual ativo`, o jogo pode selecionar esse controle.

O app registra as entradas que adicionou ao HidHide. Ao ser removido, remove somente essas entradas, deixa a lista criada por outros programas intacta e mantém os drivers instalados, pois outros apps podem depender deles.

## Abrir o monitor durante um jogo

O InputOne sempre inicia na bandeja e nunca abre o monitor automaticamente ao conectar o controle. Assim, a conexão não cobre um jogo nem rouba o foco. Clique duas vezes no ícone ou escolha **Abrir monitor** no menu para mostrar a janela.

## Steam

Com Steam aberto, o InputOne suspende a saída virtual e deixa a instância física do DS4 visível para o Steam. Ao sair do app nesse estado, ele restaura a ocultação original do controle. Para jogos fora do Steam, como os abertos pela Epic, feche o Steam e confirme que o status mostra a emulação ativa.

## Solução de problemas

- **ViGEmBus não instalado:** execute novamente o instalador ou instale o componente oficial indicado na página do projeto.
- **HidHide indisponível:** confirme que HidHide está instalado; talvez seja necessário reiniciar após instalar o driver.
- **Controle duplicado no jogo:** confirme que o InputOne está autorizado no HidHide e que o DS4 físico está oculto enquanto a emulação está ativa.
- **Sem resposta no jogo:** pressione um botão no monitor do InputOne, confira `Xbox 360 virtual ativo`, feche DS4Windows e evite emular o mesmo controle por outro programa ao mesmo tempo.

Se o app for movido de pasta depois de instalado, reinstale-o no novo local para que o caminho autorizado no HidHide continue correto.
