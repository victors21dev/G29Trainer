# G29 Trainer

> 🚧 **Em desenvolvimento.** O jogo já roda (com volante ou no modo teclado), mas ainda não foi testado a fundo no G29 e pode mudar bastante. Veja o [roadmap](#roadmap).

Jogo de treino estilo arcade para o volante **Logitech G29**, feito em C# / .NET 8 com [Raylib-cs](https://github.com/ChrisDill/Raylib-cs) e o **Logitech Steering Wheel SDK** (force feedback e LEDs de verdade).

## Modos

| # | Modo | O que treina | Force feedback / LEDs |
|---|------|--------------|------------------------|
| 01 | **Siga a linha** | Precisão e suavidade no volante | Mola-guia por dificuldade; zebra vibra ao sair da faixa; LEDs mostram a sequência |
| 02 | **Treino de freio** | Trail braking (pico, sustentação, soltura) e frear no limite sem travar | Volante pesa na frenagem; vibra no limite e forte com pneu travado; LEDs mostram a pressão-alvo |
| 03 | **Reflexo de largada** | Tempo de reação e largada com embreagem (5 rodadas) | Os LEDs do G29 viram o semáforo; tranco quando queima; vibra quando patina |
| 04 | **Ritmo no volante** | Precisão e combo, no ritmo da música | Mola-guia até a nota; tranco leve a cada compasso e quando erra; LEDs mostram o combo |
| 05 | **Treino de marcha** | Troca na hora certa, redução sem sobregiro, uso da embreagem, frenagem sem travar | LEDs viram a luz de troca; volante pesa na frenagem; vibra no limite do freio, com pneu travado e no limitador; tranco quando arranha ou passa do giro |

### Ritmo no volante

Agora com música: uma trilha sintetizada (bumbo, caixa, chimbal, baixo e arpejo sobre Lá menor, Fá, Dó e Sol) a 100, 120 ou 140 BPM conforme a dificuldade. As notas caem nas batidas, a grade de tempos desce junto e a linha de acerto pulsa no tempo.

- **Três tipos de nota**: **segurar** (fique no ângulo até a nota passar), **deslizar** (acompanhe o alvo de um ângulo até outro) e **toque** (âmbar, meio tempo).
- O volante dá um tranco leve no primeiro tempo de cada compasso.
- A música segue o relógio da partida: se o jogo engasgar, ela se ajusta sozinha.

O recorde desta versão é novo (`rhythm-v2`).

### Reflexo de largada

Antes de jogar, escolha **só acelerador** ou **com embreagem**, e se quer **subir para a 2ª** depois de largar (pelas borboletas ou pelo câmbio H, o mesmo escolhido no treino de marcha). Cada combinação tem o seu recorde (`react-v2`, `react-v2-embreagem`, `react-v2-embreagem-2a`...).

- **Com embreagem**: segure a embreagem pisada e acelere até o giro ficar na faixa verde (45% a 65%). Quando as luzes apagarem, solte a embreagem. Giro abaixo de 30% morre; acima de 65% patina (pneu chiando, volante vibrando e menos tração), e acima de 85% patina muito.
- **Piscada falsa**: às vezes as luzes apagam por um instante e voltam. Quem larga nela queima.
- **Consistência**: além da média e do melhor tempo, o resultado mostra o desvio entre as rodadas (quanto menor, melhor).

### Siga a linha

Um traçado de pista desce pela tela: retas, curvas longas, grampos, chicanes e S, sempre na mesma ordem para os recordes compararem. O nome de cada trecho aparece onde ele começa, e o canto da tela mostra o trecho atual e a **próxima curva**, com quanto tempo falta.

- **Duas notas**: **precisão** (tempo dentro da faixa) e **suavidade** (sem trancos). A suavidade compara a aceleração do seu volante com a que a linha pede, então seguir a linha certinho dá 100% e correções bruscas derrubam a nota (aparece "BRUSCO!"). Dentro da faixa, movimento brusco vale metade dos pontos.
- **Ajuda do volante** pela dificuldade: mola-guia forte no fácil, fraca no normal e desligada no difícil (só um leve retorno ao centro).
- **Zebra**: saiu da faixa, o volante vibra e o pneu "bate", mais forte quanto mais longe.

O recorde desta versão é novo (`line-v2`). O da versão antiga continua guardado em `records.json`.

### Treino de freio

Você acelera na reta (o câmbio é automático), vêm as placas **3, 2, 1** e o **FREIE!**. Na hora do "FREIE!", o jogo calcula a curva de pressão ideal para o carro chegar na curva na velocidade certa, simulando o próprio carro a partir da velocidade em que você chegou. O título acompanha a fase: **FREIE!**, **SEGURE NO LIMITE** e **SOLTE AOS POUCOS** (com um bipe descendo).

- **Três tipos de curva**: grampo (freada forte e soltura longa), curva rápida (freada leve e curta) e chicane (um toque, solta e freia de novo).
- **Pneu travando**: acima de 85% de pedal o pneu trava, o carro freia menos, o volante vibra forte e o pneu chia. O ideal é segurar logo abaixo disso.
- **Nota de cada freada**: **pico** (rapidez para chegar na pressão), **sustentação** (perto do alvo, sem travar), **soltura** (aliviando aos poucos) e **curva** (velocidade de entrada), mais uma dica da falha que causou o resto.

O recorde desta versão é novo (`brake-v2`). O recorde da versão antiga continua guardado em `records.json`.

### Treino de marcha

Antes de jogar, escolha **borboletas** ou **câmbio H** (Driving Force Shifter) e **com** ou **sem embreagem**. Cada combinação tem o seu recorde.

- **Retas**: suba marcha quando todos os LEDs acenderem (faixa verde do conta-giros). Trocar cedo ou ficar batendo no limitador vale menos.
- **Frenagens**, em etapas:
  1. **Placas de freada** ("FREADA EM 3, 2, 1"): o jogo avisa em que marcha é a curva. Continue acelerando.
  2. **FREIE!** no ponto de freada (alarme). Pisar no freio logo vale pontos.
  3. **REDUZA AGORA**: cada redução só libera quando a velocidade cabe na marcha de baixo. Nessa hora toca um bipe duplo, os LEDs do G29 piscam e a coluna **REDUÇÕES** no meio da tela mostra a marcha liberada. Antes de liberar, a coluna e o velocímetro (faixa verde) mostram a velocidade em que a próxima redução entra. Reduzir antes conta como "cedo" (e pode dar sobregiro); demorar conta como "atrasada". No câmbio H dá para pular marchas já liberadas.
  4. **Curva**: chegue na marcha pedida abaixo da velocidade da curva antes da barra acabar.
- **Freio no limite**: acima de 85% de pedal com o carro andando, o pneu trava. O carro freia menos, o volante vibra forte e o pneu chia. Entre 65% e 85% é a frenagem ideal: vibração leve e "FREIO NO LIMITE" na tela. Quanto mais forte a frenagem, mais pesado fica o volante.
- **Com embreagem**: pise além da linha antes de trocar. Trocar sem ela arranha a marcha. No câmbio H, pisar na embreagem com a alavanca já na marcha deixa ela entrar.
- **Tempo de troca**: com embreagem ou câmbio H, o tempo entre desacoplar e acoplar o motor é medido, e trocas rápidas ganham bônus.

A mesma tela mostra os botões das borboletas e de cada marcha. Se puxar ou engatar e a linha não acender, use **GRAVAR** e aperte o controle certo.

Cada modo guarda o próprio recorde.

## Som

Todos os sons são gerados pelo próprio jogo na hora de abrir: não há arquivos de áudio.

- Bipes de menu, contagem 3-2-1, largada e um tique em cada um dos três últimos segundos
- Sons de acerto, perfeito, erro, combo e sequência perdida em cada modo; fanfarra quando bate recorde
- No **reflexo de largada**, um bipe a cada luz que acende. Quando as luzes apagam, fica em silêncio, então a reação é pelo olho.
- No **treino de marcha**: motor que acompanha o giro e o acelerador, corte no limitador, vento e rodagem com a velocidade, pneu chiando quando trava, "clunk" de cada marcha, marcha arranhando e motor em sobregiro
- No **siga a linha**, o som de zebra quando sai da faixa
- No **ritmo no volante**, a trilha da música (veja acima)

O volume fica em **CONFIGURAÇÕES** no menu. No próprio menu dá para escolher a dificuldade (fácil, normal ou difícil) e a duração (30, 60 ou 90 s).

## Histórico e configurações

- **HISTÓRICO** (no menu, ou **VER EVOLUÇÃO** no resultado): gráfico da pontuação nas últimas 30 partidas de cada modo e combinação de opções, com o recorde tracejado e uma dica ao passar o mouse sobre cada partida. Ao lado: número de partidas, recorde, média das últimas 10, tendência (últimas 10 contra as 10 anteriores) e a lista das últimas partidas. ← → trocam o modo, ↑ ↓ a combinação. Fica salvo em `%AppData%\G29Trainer\history.json` (até 200 partidas por combinação).
- **CONFIGURAÇÕES**: tolerância do volante e do freio, força da mola-guia, força máxima do volante (com aviso acima de 80%), force feedback ligado ou desligado e volume. **Restaurar padrões** volta só esses ajustes; a calibração fica como está.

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
- `Volume`: volume geral de 0 a 100 (padrão 80)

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
Audio/                 motor de áudio (raylib) e síntese dos efeitos
UI/Ui.cs               tema arcade, fontes e helpers de desenho
UI/Gauges.cs           conta-giros, velocímetro e luz de troca
Scenes/                Scene (base) + menu, calibração, preparo do câmbio, partida e resultado
Modes/                 GameMode (base) + os 5 modos
Modes/Car/             carro simulado (CarSim) e o que ele faz sentir e ouvir (CarFeedback)
tests/                 testes automáticos (xUnit)
```

- **Nova tela**: herde de `Scene`, implemente `Update` e `Draw` e navegue com `Ctx.Go(...)`. Cliques de botão no `Draw` passam por `Defer(...)` e são aplicados no próximo `Update`.
- **Novo modo**: herde de `GameMode`, implemente `Update`, `Draw`, `Hud`, `Info` e `Result` e adicione uma entrada em `ModeCatalog`. O modo só conversa com o volante pela interface `IForceFeedback` e com o som pela `IAudio`, então o teto de força vale automaticamente e o modo dá para testar sem volante.
- **Modo com carro**: use `CarSim` (velocidade, giro, marchas, limitador, pneu travando), `CarFeedback` (volante pesado na frenagem, vibrações e som do motor) e `Gauges` (mostradores), como o treino de marcha.

## Testes

```
dotnet test tests/G29Trainer.Tests
```

Os testes jogam os modos frame a frame com um volante e um áudio de mentira, sem G29 e sem abrir janela. Por isso a lógica de `Update` não pode chamar a raylib (nada de `Ui.Blink` ou `Raylib.GetTime` ali; use o relógio `T` do modo). O CI roda os testes em todo pull request.

## Roadmap

- [x] Quatro modos de treino, calibração e recordes
- [x] Force feedback com teto de força e parada automática
- [ ] Teste completo com o G29 (eixos, sentido do FFB, LEDs)
- [x] Suporte ao câmbio H (Driving Force Shifter) e um modo de troca de marcha
- [ ] Teste do treino de marcha com o câmbio H de verdade (números dos botões)
- [x] Histórico de partidas com gráfico de evolução por modo
- [x] Ritmo com música sintetizada, notas na batida, deslizar e toque
- [x] Reflexo de largada com embreagem, troca para a 2ª, piscada falsa e consistência
- [x] Siga a linha com traçado de pista, nota de suavidade, zebra e ajuda por dificuldade
- [x] Treino de freio com carro, curvas variadas e nota por fase
- [x] Sons arcade (bip da largada, acerto, erro) e som de motor no treino de marcha
- [x] Tela de configurações dentro do jogo (tolerância, ganho do FFB, MaxForce)
- [ ] Executável (.exe) para baixar nas Releases

## Licença

Código sob a licença [MIT](LICENSE). O Logitech Steering Wheel SDK e a sua DLL pertencem à Logitech, têm licença própria e não são distribuídos neste repositório.
