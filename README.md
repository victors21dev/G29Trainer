# G29 Trainer

Jogo de treino estilo arcade para o volante **Logitech G29**, em C# / .NET 8 com [Raylib-cs](https://github.com/ChrisDill/Raylib-cs) e o **Logitech Steering Wheel SDK** (force feedback e LEDs de verdade).

## Modos

| # | Modo | O que treina | Force feedback / LEDs |
|---|------|--------------|------------------------|
| 01 | **Siga a linha** | Suavidade no volante | Mola-guia puxa para a linha; LEDs mostram a sequência |
| 02 | **Treino de freio** | Trail braking (pico, sustentação, soltura) | Vibração quando a pressão foge da curva; LEDs mostram a pressão-alvo |
| 03 | **Reflexo de largada** | Tempo de reação (5 rodadas) | Os LEDs do G29 viram o semáforo; tranco quando a largada é queimada |
| 04 | **Ritmo no volante** | Precisão e combo | Mola-guia até a nota; tranco quando erra; LEDs mostram o combo |

Cada modo guarda o próprio recorde. O menu também tem dificuldade (fácil/normal/difícil), duração (30/60/90 s) e liga/desliga do force feedback.

## Requisitos

- Windows 10/11 x64
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- **Logitech G HUB** instalado e aberto (o SDK depende dele)
- **Logitech Steering Wheel SDK**: baixe em <https://www.logitechg.com/en-us/developers> (seção *Steering Wheel SDK*)

## Configuração

1. Extraia o SDK e copie a DLL **x64**:
   `LogitechSteeringWheelSDK\Lib\GameEnginesWrapper\x64\LogitechSteeringWheelEnginesWrapper.dll`
   para a pasta `lib\` deste projeto. O `.csproj` copia a DLL para a saída do build automaticamente.
2. *(Opcional)* Para usar a fonte do protótipo, baixe Chakra Petch no Google Fonts e coloque
   `ChakraPetch-Medium.ttf` e `ChakraPetch-Bold.ttf` em `assets\fonts\`. Sem elas o jogo usa a Segoe UI do Windows.
3. Rode:
   ```
   dotnet run
   ```

Sem a DLL ou sem volante o jogo abre do mesmo jeito, no **modo teclado**: A/D ou ←/→ giram o volante, W/↑ acelera e S/↓ freia.

## Primeira vez: calibração

Abra **Calibrar controles** no menu:

- **Faixa de operação**: escolha a mesma do G HUB (360°, 540° ou 900°). O jogo também aplica a faixa no volante via SDK.
- **Eixos**: gire o volante e pise em cada pedal. Se a barra que mexe não for a marcada, clique em VOL / ACEL / FREIO / EMBR na linha certa.
  Padrão do G29 com pedais separados: volante = lX, acelerador = lY, freio = lRz, embreagem = Slider 0.
- **Pedais invertidos**: deixe em SIM se o pedal mostra 100% solto.
- **Testar FFB → Mola**: o volante deve ser puxado para a **direita**. Se for para a esquerda, ligue **Inverter FFB**.

Tudo fica salvo em `%AppData%\G29Trainer\settings.json`. Ali você também pode mudar:

- `MaxForce`: teto de força, padrão 60%
- `FfbGain`: intensidade da mola-guia
- `ToleranceDeg` e `BrakeTolerance`: tamanho da faixa de acerto
- `ButtonSelect` e `ButtonBack`: botões do volante para confirmar e voltar (padrão X = 0, O = 2)

Os recordes ficam em `%AppData%\G29Trainer\records.json`.

## Controles

| Ação | Teclado | G29 |
|------|---------|-----|
| Navegar | Setas | D-pad |
| Confirmar | Enter | X |
| Voltar / pausar | Esc | O |

## Segurança do force feedback

- Toda força passa pelo teto de `MaxForce` (60% por padrão).
- Os efeitos param ao pausar, ao terminar a partida, ao sair e quando a janela perde o foco (o SDK só funciona com a janela em foco).
- O G29 tem proteção de superaquecimento. Se o FFB sumir depois de muito tempo, deixe o volante esfriar.

## Estrutura

```
App.cs                 loop principal e cenas (menu, calibração, jogo, resultado)
Settings.cs            configurações e recordes (JSON)
Native/LogitechGSDK.cs P/Invoke do Steering Wheel SDK
Input/WheelDevice.cs   leitura do G29 + teclado, implementação do force feedback
UI/Ui.cs               tema arcade, fontes e helpers de desenho
Modes/                 GameMode (base) + os 4 modos
```

Para criar um modo novo: herde de `GameMode`, implemente `Update`, `Draw`, `Hud`, `Info` e `Result`, e adicione uma entrada em `ModeCatalog`.

## Licença

Código sob a licença [MIT](LICENSE). O Logitech Steering Wheel SDK e a sua DLL pertencem à Logitech, têm licença própria e não são distribuídos neste repositório.
