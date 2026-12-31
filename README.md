# Computer Temps

<a href="https://macro-deck.app/store/dev.neonluminati.temps"><img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png" height="56"></a>

Macro Deck 3 plugin that shows CPU, GPU, RAM, and SSD temperatures on the deck. It reads the Linux hardware sensors already exposed by the kernel. Readings stay on the computer.

The same package runs on Linux x64 and Linux arm64.

## What it shows

- A deck widget that graphs CPU, GPU, RAM, or a chosen SSD temperature the same way the built-in History Graph widgets graph load.
- A single cell shows one device. Both RAM slots can share one tile, RAM 1 on top and RAM 2 on the bottom. Stretch the widget across a row to graph CPU, GPU, RAM, and each SSD side by side, labelled with the device name.
- Stretch the widget to two columns and several rows to show a dashboard of the clock, CPU load, GPU load, RAM usage, and the temperature graphs. Widget settings choose which of those readings appear, the order they appear in, list each SSD and RAM module, and let you rename them. Names sit in the top left of each reading.
- The existing widget settings stay available: device, Celsius or Fahrenheit, title, name size and colour, number size and colour, graph colour, subtitle, wide-tile sensors, both RAM slots, each SSD, the temperature scale, accent colour, thresholds, background, and actions. The title starts as the device name and can be changed. The name sits in the top left and the number stays in the centre of the tile. A coolant temperature option is available when the cooler publishes that reading through the kernel, liquidctl, a Commander control app, or the Commander itself.
- Variables `temps_cpu`, `temps_gpu`, `temps_coolant`, `temps_ram`, and `temps_ssd` if you want the numbers on other buttons. `temps_ram` and `temps_ssd` are the hottest module and drive.

Supported sensors include AMD and Intel CPU chips, AMD, NVIDIA, and Intel graphics, coolant temperature from kernel cooler sensors, liquidctl, a Commander control app, or a Corsair Commander, RAM modules that publish `spd5118`, `jc42`, or `ee1004`, NVMe drives, and SATA SSDs that publish `drivetemp`. A machine that does not expose one of those sensors shows a dash for that reading.

## Set up

1. Install Computer Temps from the Macro Deck Store, or install a local `.macroDeckPlugin` package from Integrations.
2. Add the Computer Temps widget to a deck page.
3. Drag it wider so it sits as a bar.

## License

MIT. See [LICENSE](LICENSE).
