# Changelog

## 1.0.10

- Name the graphics drivers that provide GPU temperature and GPU load, including NVIDIA and Intel.
- Name Cooler Control as the Commander control app, and document direct USB/HID coolant reads.
- Shorten the Store description so it states what the plugin shows.

## 1.0.9

- Let the reading order on wide tiles and the dashboard be changed in widget settings.

## 1.0.8

- Put graph names back in the top left.
- Add a coolant temperature option from kernel cooler sensors, liquidctl, a Commander control app, or a Corsair Commander when no other app is using it.

## 1.0.7

- List each SSD and RAM module so it can be shown or hidden, with a custom name.
- Give each RAM module its own dashboard cell and add more space between readings.
- Move graph names to the top right and allow those names to be edited.
- Make a transparent dashboard background clear the tile face as well.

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
