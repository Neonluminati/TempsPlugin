# Computer Temps

<a href="https://macro-deck.app/store/dev.neonluminati.temps"><img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png" height="56"></a>

Macro Deck 3 plugin that shows CPU, GPU, and SSD temperatures on the deck. It reads the Linux hardware sensors already exposed by the kernel. Readings stay on the computer.

The same package runs on Linux x64 and Linux arm64.

## What it shows

- A deck widget that graphs CPU, GPU, or a chosen SSD temperature the same way the built-in History Graph widgets graph load.
- A single cell shows one device. Stretch the widget across a row to graph CPU, GPU, and each SSD side by side, labelled with the drive name.
- Widget settings for the device, title, subtitle, which sensors to show, the temperature scale, accent colour, thresholds, background, and actions, in the same way as the built-in load graphs. The title starts as the device name and can be changed.
- Variables `temps_cpu`, `temps_gpu`, and `temps_ssd` if you want the numbers on other buttons. `temps_ssd` is the hottest SSD.

Supported sensors include AMD and Intel CPU chips, AMD, NVIDIA, and Intel graphics, NVMe drives, and SATA SSDs that publish `drivetemp`. A machine that does not expose one of those sensors shows a dash for that reading.

## Set up

1. Install Computer Temps from the Macro Deck Store, or install a local `.macroDeckPlugin` package from Integrations.
2. Add the Computer Temps widget to a deck page.
3. Drag it wider so it sits as a bar.

## License

MIT. See [LICENSE](LICENSE).
