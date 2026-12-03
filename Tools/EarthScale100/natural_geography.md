# Earth natural geography

`EarthNaturalGeography.bytes` supplies the live Earth map with seven continental labels, five ocean labels and Chinese names for physical regions. Picking a position uses degrees east and north together with the surface under the pointer. Rivers use the surrounding land region. A named inland lake takes precedence over its surrounding land region. Open water without a named local feature returns its ocean basin.

## Surveys

| Input | Role |
| --- | --- |
| [Natural Earth v5.1.2, commit f1890d9](https://github.com/nvkelso/natural-earth-vector/tree/f1890d9f152c896d250a77557a5751a93d494776/geojson) | The 1:10 million physical regions, marine areas and lakes supply names and geometry. The 1:50 million map units supply island coastlines and fill gaps between the generalized continental outlines. Natural Earth makes its vector data available in the [public domain](https://www.naturalearthdata.com/about/terms-of-use/). |
| [NOAA World Ocean Atlas 2023 basin masks](https://www.ncei.noaa.gov/data/oceans/woa/WOA23/MASKS/) | Surface values from the one-degree basin mask assign ocean basins in open water and marginal seas. Appendix 1 of the [WOA23 product documentation](https://www.ncei.noaa.gov/data/oceans/woa/WOA23/DOCUMENTATION/WOA23_Product_Documentation.pdf) defines the basin codes. |
| [NOAA ETOPO 2022](https://doi.org/10.25921/fd45-gt74) | The repository's ice-surface relief overview at five arc minutes supplies the relief of the Chinese alluvial plains. Input dimensions, coordinate registration and SHA-256 are recorded in [metadata.json](../../Examples/EarthScale100/global/metadata.json). |

The baker verifies the SHA-256 of each input. Names use Natural Earth's Chinese attributes, OpenCC simplified forms and physical-name corrections such as 佛罗里达半岛 and 日本列岛. Political footprints such as the entire state of Alaska or the island possessions of Kiribati are excluded from the local labels. Repeated parts of a single named feature share a label where source identifiers match. Chart prominence uses the Natural Earth scale rank. At a pick, physical landforms take precedence over general areas, and the smaller overlapping footprint takes precedence within each group.

## Geographic conventions

- Continental outlines follow Natural Earth's physical polygons through Eurasia, including the Ural and Turkish Straits divides. New Guinea, the Pacific island groups and Australia belong to Oceania. Greenland belongs to North America, Hawaii to Oceania, the Canaries to Africa and the Azores to Europe. Geographic island membership takes priority over a distant sovereign state's map-unit classification. In small coastline gaps the parent continent comes from the nearest mapped continental or island region on a sphere.
- Ocean sectors north and south of the equator share a Pacific or Atlantic parent. A 60° S boundary defines the Southern Ocean. Between 50° S and 60° S, beyond WOA's analysis boundary, the local sector follows the Cape Horn, Cape Agulhas and Tasmania meridians. Known marginal seas retain their draining basin, including the Mediterranean and Black Sea in the Atlantic and the Red Sea and Persian Gulf in the Indian Ocean. The endorheic Caspian is an inland lake.
- The Sinai peninsula follows the Egyptian coast east of a generalized Port Said–Suez canal trace. Iberia uses the mainland coast south of the Pyrenees, including the small French-side area selected along the divide. The Italian peninsula uses mainland Italy south of the approximate La Spezia–Rimini isthmus. The three supplements use Natural Earth coastlines.
- In China the North China Plain follows the Huang–Huai–Hai side of the generalized Tongbai–Dabie and Jianghuai drainage divide. This corrects a source polygon that extends south past Shanghai. The middle and lower Yangtze plain follows the Yichang–estuary corridor and includes the Jianghan, Dongting and Poyang lowlands. Selected five-arc-minute relief cells have average elevation at or below 80 m, within the specified valley envelope and the land outline. The conventional extent is described in a [remote-sensing study of the middle and lower Yangtze plain](https://doi.org/10.11834/jrs.20265019).
- The Yangtze delta uses the Zhenjiang–Yangzhou apex, the Taihu lowlands and the coast north of Hangzhou Bay. The Pearl delta uses the low plain around the Sanshui, Shilong and Yamen distributaries. The respective average elevation ceilings of 55 m and 45 m allow for generalized survey cells and exclude surrounding uplands. These are game-scale physiographic approximations derived from ETOPO and Natural Earth. Their inputs resolve roughly 8–9 km in eastern China. Picks on estuary water use marine geography. [Yangtze apex](https://doi.org/10.3390/w14162478) · [Southern Yangtze delta](https://doi.org/10.1002/gea.21945) · [Pearl delta geographic description](https://openjicareport.jica.go.jp/pdf/11667912_02.pdf#page=46)

## Rebuilding

Run from the repository root with Python, NumPy, Shapely, SciPy and OpenCC. The verified build used NumPy 2.4.4, Shapely 2.1.2, SciPy 1.17.1 and opencc-python-reimplemented 0.1.7.

```sh
python -m pip install numpy==2.4.4 shapely==2.1.2 scipy==1.17.1 opencc-python-reimplemented==0.1.7
python Tools/EarthScale100/bake_natural_geography.py --cache <source-cache>
python Tools/EarthScale100/bake_natural_geography.py --cache <source-cache> --offline --check
```

The first bake retrieves missing source files. The second verifies the inputs and compares the rebuilt resource byte-for-byte. Running the game uses only the shipped resource. The shared regression entry point runs both Earth and generated-world checks.

```sh
dotnet run --project Validation/FlatWorld/FlatWorld.Core.Tests.csproj -- --natural-geography
```

## Coordinates and storage

The baker tests polygon containment, including holes and separate islands, on an 8192 × 4096 grid. The spacing is approximately 0.044° or 4.9 km at the equator. An islet or named lake smaller than four grid-cell areas that falls between all sampled centres retains the cell containing its surveyed interior point. Its name is used only on the matching surface. Natural Earth generalizes physical boundaries for map labelling. A narrow marine feature can fall between centres and a regional transition can span several game tiles. Unknown local regions retain their actual continental or ocean parent. Longitude wraps at the antimeridian and polar latitudes use the cap row.

The little-endian `ONG1` resource stores the dimensions, a UTF-8 label catalogue with anchors and ranks, and three row indexes for land, marine water and named inland lakes. Each row contains only changes in the address. A run stores its starting column and a 16-bit address with a four-bit parent and a twelve-bit region. Lake runs supply only the region. The reader bounds-checks the rows once. A pick uses a binary search in the applicable row with no per-pick allocation or map-size scan.
