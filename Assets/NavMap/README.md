# Навигационная карта BattleShip

Откройте `Assets/NavMap/NavigationChart/NavigationChart.unity` в Unity и нажмите Play. Сцену также можно открыть через **Tools → Navigation Chart → Open Scene**.

Перемещайте карту перетаскиванием с зажатой ЛКМ, стрелками или клавишами WASD. Колесо меняет масштаб относительно курсора, клавиши `+` и `−` — относительно центра экрана. Источник данных меняется на переходах `10000 → 4000` и `1000 → 500`.

В редакторе карта читает `Assets/NavMap/Terrain` по умолчанию. В папке сохраняется структура `Data/Terrain` из SH4: два растра `Maps`, индекс и архив `Data/TerrainData.BFI` и `Data/TerrainData.BFD`, а также два локальных квадрата ZHF. `TerMaps.cfg` содержит исходные уровни зума. Поле `Terrain Directory` позволяет указать другую папку с такой же структурой. В отдельной сборке путь по умолчанию — `StreamingAssets/NavigationChart`.

Палитры `gradient.tga`, `gradient3.tga` и фактура `Color.dds` лежат в `NavigationChart/Resources/NavigationChartPalette`. Они назначены в материале `NavigationChart/Resources/NavigationChart.mat`. Откройте этот материал в Inspector, чтобы менять текстуры, интенсивность фактуры и параметры береговой обводки. Индексы высот и глубин карта создаёт во время работы.
