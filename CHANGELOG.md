# Changelog

## 1.0.6

- Stretch the widget to two columns and several rows to show the clock, load, usage, and temperature dashboard.
- Add dashboard options for the clock, CPU load, GPU load, RAM usage, and each temperature.
- Keep the existing single-cell, wide-tile, RAM, colour, unit, and threshold settings.

## 1.0.5

- Draw both RAM slots on one tile again. The stacked layout no longer fails to open.
- Put the device name back in the top corner. The temperature number stays centred.
- Add a separate graph colour option.

## 1.0.4

- Centre the temperature numbers and names on the widget.
- Add size and colour options for the names and the numbers.
- Add a Celsius or Fahrenheit option.
- Read RAM temperatures and let the widget graph each module.
- Add an option to show both RAM slots on one tile, RAM 1 on top and RAM 2 on the bottom.

## 1.0.3

- Let the widget pick the CPU, GPU, or a specific SSD, named by model and device.
- Name the graph after the selected device, and keep the title editable.
- Graph each SSD on a wide tile so every drive is identifiable.

## 1.0.2

- Fix the widget settings panel so the configuration fields appear.
- Draw temperatures as history graphs, matching the built-in load widgets.

## 1.0.1

- Draw the Computer Temps widget again.
- Add widget settings for title, subtitle, sensors, scale, colours, thresholds, appearance, and actions.

## 1.0.0

- Add a Computer Temps deck widget for Linux CPU, GPU, and SSD temperatures.
- Publish `temps_cpu`, `temps_gpu`, and `temps_ssd` variables.
