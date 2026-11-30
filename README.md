# G29 Trainer

> 🚧 **Em desenvolvimento.** O jogo já roda (com volante ou no modo teclado), mas ainda não foi testado a fundo no G29 e pode mudar bastante. Veja o [roadmap](#roadmap).

Jogo de treino estilo arcade para o volante **Logitech G29**, feito em C# / .NET 8 com [Raylib-cs](https://github.com/ChrisDill/Raylib-cs) e o **Logitech Steering Wheel SDK** (force feedback e LEDs de verdade).

## Modos

| # | Modo | O que treina | Force feedback / LEDs |
|---|------|--------------|------------------------|
| 01 | **Siga a linha** | Suavidade no volante | Mola-guia puxa para a linha; LEDs mostram a sequência |
| 02 | **Treino de freio** | Trail braking (pico, sustentação, soltura) | Vibração quando a pressão foge da curva; LEDs mostram a pressão-alvo |
| 03 | **Reflexo de largada** | Tempo de reação (5 rodadas) | Os LEDs do G29 viram o semáforo; tranco quando a largada é queimada |
| 04 | **Ritmo no volante** | Precisão e combo | Mola-guia até a nota; tranco quando erra; LEDs mostram o combo |
| 05 | **Treino de marcha** | Troca na hora certa, redução sem sobregiro, uso da embreagem | LEDs viram a luz de troca; vibra no limitador; tranco quando arranha ou passa do giro |

### Treino de marcha

Antes de jogar, escolha **borboletas** ou **câmbio H** (Driving Force Shifter) e **com** ou **sem embreagem**. Cada combinação tem o seu recorde.

- **Retas**: suba marcha quando todos os LEDs acenderem (faixa verde do conta-giros). Trocar cedo ou ficar batendo no limitador vale menos.
- **Frenagens**: o jogo pede uma marcha (por exemplo "reduza para a 3ª"). Freie antes de reduzir, ou o motor passa do giro máximo.
- **Com embreagem**: pise além da linha antes de trocar. Trocar sem ela arranha a marcha. No câmbio H, pisar na embreagem com a alavanca já na marcha deixa ela entrar.
- **Tempo de troca**: com embreagem ou câmbio H, o tempo entre desacoplar e acoplar o motor é medido, e trocas rápidas ganham bônus.

A mesma tela mostra os botões das borboletas e de cada marcha. Se puxar ou engatar e a linha não acender, use **GRAVAR** e aperte o controle certo.

Cada modo guarda o próprio recorde. No menu também dá para escolher a dificuldade (fácil, normal ou difícil), a duração (30, 60 ou 90 s) e ligar ou desligar o force feedback.

## Requisitos

- Windows 10/11 x64
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) ou mais novo
- **Logitech G HUB** instalado e aberto (o SDK depende dele)
- **Logitech Steering Wheel SDK**: baixe no [Logitech G Developer Alliance](https://www.logitechg.com/en-us/programs/developer-alliance)

## Como rodar

1. Extraia o SDK e copie a DLL **x64**
   `LogitechSteeringWheelSDK\Lib\GameEnginesWrapper\x64\LogitechSteeringWheelEnginesWrapper.dll`
   para a pasta `lib\` deste projeto. O `.csproj` copia a DLL para a saída do build.
   A DLL é da Logitech e não vem neste repositório.
2. *(Opcional)* Para usar a fonte do protótipo, baixe a Chakra Petch no Google Fonts e coloque
   `ChakraPetch-Medium.ttf` e `ChakraPetch-Bold.ttf` em `assets\fonts\`. Sem elas, o jogo usa a Segoe UI do Windows.
3. Rode:
   ```
   dotnet run
   ```

Sem a DLL ou sem volante, o jogo abre do mesmo jeito no **modo teclado**: A/D ou ←/→ giram o volante, W/↑ acelera e S/↓ freia. No treino de marcha, E sobe, Q reduz, 1 a 6, N e R fazem o papel do câmbio H e C é a embreagem.

## Primeira vez: calibração

Abra **Calibrar controles** no menu:

- **Faixa de operação**: escolha a mesma do G HUB (360°, 540° ou 900°). O jogo também aplica a faixa no volante pelo SDK.
- **Eixos**: gire o volante e pise em cada pedal. Se a barra que mexe não for a marcada, clique em VOL, ACEL, FREIO ou EMBR na linha certa.
  Padrão do G29 com pedais separados: volante = lX, acelerador = lY, freio = lRz, embreagem = Slider 0.
- **Pedais invertidos**: deixe em SIM se o pedal solto mostra 100%.
- **Botões e D-pad**: a tela mostra os números dos botões apertados. Use isso para conferir o X (0) e o O (2).
- **Testar FFB → Mola**: o volante deve ser puxado para a **direita**. Se for para a esquerda, ligue **Inverter FFB**.

Tudo fica salvo em `%AppData%\G29Trainer\settings.json`. Lá você também pode mudar:

- `MaxForce`: teto de força, padrão 60%
- `FfbGain`: intensidade da mola-guia
- `ToleranceDeg` e `BrakeTolerance`: tamanho da faixa de acerto
- `ButtonSelect` e `ButtonBack`: botões do volante para confirmar e voltar (padrão X = 0, O = 2)
- `Difficulty`: `"facil"`, `"normal"` ou `"dificil"`
- `ButtonShiftUp` e `ButtonShiftDown`: borboletas direita e esquerda (padrão 4 e 5)
- `ShifterButtons`: botões do câmbio H, na ordem 1ª a 6ª e ré (padrão 12 a 18)
- `ShiftMethod` e `UseClutch`: `"borboleta"` ou `"cambioH"`, e se a embreagem é obrigatória

Os recordes ficam em `%AppData%\G29Trainer\records.json`.

## Controles

| Ação | Teclado | G29 |
|------|---------|-----|
| Navegar | Setas | D-pad |
| Confirmar | Enter | X |
| Voltar / pausar | Esc | O |
| Subir / reduzir marcha | E / Q | Borboleta direita / esquerda |
| Câmbio H | 1 a 6, N, R | Driving Force Shifter |
| Embreagem | C | Pedal da esquerda |

## Segurança do force feedback

- **Teto de força**: a soma de todos os efeitos ativos (mola, tranco e vibração) nunca passa de `MaxForce` (60% por padrão). Tranco e vibração reservam uma parte do orçamento e a mola usa o que sobra.
- **Parada automática**: os efeitos param ao pausar, ao terminar a partida, ao sair (inclusive por Ctrl+C no terminal ou por erro inesperado) e no instante em que a janela perde o foco.
- O G29 tem proteção contra superaquecimento. Se o FFB sumir depois de muito tempo de uso, deixe o volante esfriar.

## Estrutura

```
Program.cs             ponto de entrada
App.cs                 janela, loop principal e troca de cenas
Settings.cs            configurações e recordes (JSON)
Native/LogitechGSDK.cs P/Invoke do Steering Wheel SDK
Input/WheelDevice.cs   leitura do G29 + teclado; force feedback com teto de força
UI/Ui.cs               tema arcade, fontes e helpers de desenho
Scenes/                Scene (base) + menu, calibração, preparo do câmbio, partida e resultado
Modes/                 GameMode (base) + os 5 modos
```

- **Nova tela**: herde de `Scene`, implemente `Update` e `Draw` e navegue com `Ctx.Go(...)`. Cliques de botão no `Draw` passam por `Defer(...)` e são aplicados no próximo `Update`.
- **Novo modo**: herde de `GameMode`, implemente `Update`, `Draw`, `Hud`, `Info` e `Result` e adicione uma entrada em `ModeCatalog`. O modo só conversa com o volante pela interface `IForceFeedback`, então o teto de força vale automaticamente.

## Roadmap

- [x] Quatro modos de treino, calibração e recordes
- [x] Force feedback com teto de força e parada automática
- [ ] Teste completo com o G29 (eixos, sentido do FFB, LEDs)
- [x] Suporte ao câmbio H (Driving Force Shifter) e um modo de troca de marcha
- [ ] Teste do treino de marcha com o câmbio H de verdade (números dos botões)
- [ ] Histórico de partidas com gráfico de evolução por modo
- [ ] Sons arcade (bip da largada, acerto, erro)
- [ ] Tela de configurações dentro do jogo (tolerância, ganho do FFB, MaxForce)
- [ ] Executável (.exe) para baixar nas Releases

## Licença

Código sob a licença [MIT](LICENSE). O Logitech Steering Wheel SDK e a sua DLL pertencem à Logitech, têm licença própria e não são distribuídos neste repositório.
