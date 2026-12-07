# Núcleos libretro de Windows

Los emuladores de EmulaGames Windows son los mismos que los de EmulaGames Android, pero compilados para
Windows de 64 bits. Van **dentro del `.exe`** (como recursos) y la app los copia a
`%LOCALAPPDATA%\EmulaGames\nucleos` la primera vez que se juega a cada consola.

Se descargaron el 07-12-2026 del buildbot oficial de libretro (compilaciones «nightly»). La NEO-GEO usa el mismo
núcleo que MAME (sus juegos son recreativas de SNK con la BIOS `neogeo.zip`):

| Archivo | Consola | Origen | Tamaño | SHA-256 | Licencia |
|---|---|---|---|---|---|
| `mgba_libretro.dll` | Game Boy, Game Boy Color, Game Boy Advance | https://buildbot.libretro.com/nightly/windows/x86_64/latest/mgba_libretro.dll.zip | 3 045 973 B | `d90365d5d6b779efb1d45957b3de76deaac0472c0adb09a408b263f2687b2a75` | MPL-2.0 |
| `pcsx_rearmed_libretro.dll` | PlayStation | https://buildbot.libretro.com/nightly/windows/x86_64/latest/pcsx_rearmed_libretro.dll.zip | 7 055 360 B | `171b67a02606c02536730a9f0dc110c0be63051e8889aa7214ae6e3069cf8c4f` | GPL-2.0 |
| `ppsspp_libretro.dll` | PSP | https://buildbot.libretro.com/nightly/windows/x86_64/latest/ppsspp_libretro.dll.zip | 15 957 504 B | `bdfdec8a4e997723c1896a903597c93550562e620c772f5e6be6b07a54707e76` | GPL-2.0 o posterior |
| `PPSSPP.zip` | PSP (fuentes y archivos de sistema de PPSSPP, no es la BIOS de Sony) | https://buildbot.libretro.com/assets/system/PPSSPP.zip | 9 994 324 B | `551e551b63bf3043d33dc0942ad02ccdc0d276383799f339f89b3a922dfe1842` | GPL-2.0 o posterior |
| `genesis_plus_gx_libretro.dll` | Mega Drive | https://buildbot.libretro.com/nightly/windows/x86_64/latest/genesis_plus_gx_libretro.dll.zip | 8 942 011 B | `85ea862827d8d06b8d6266535b8f7803c159a67be67c1478c414387d9e7a5931` | Licencia de Genesis Plus GX (uso **no comercial**) |
| `mame2003_plus_libretro.dll` | Recreativas (MAME) y NEO-GEO | https://buildbot.libretro.com/nightly/windows/x86_64/latest/mame2003_plus_libretro.dll.zip | 35 053 568 B | `fb697676225e9f174180d1df3256951505c72ba15868423e56f65bd2e69b72d9` | Licencia de MAME (uso **no comercial**) |

Código fuente de cada uno:

- mGBA: https://github.com/libretro/mgba
- PCSX ReARMed: https://github.com/libretro/pcsx_rearmed
- PPSSPP: https://github.com/hrydgard/ppsspp
- Genesis Plus GX: https://github.com/libretro/Genesis-Plus-GX
- MAME 2003-Plus: https://github.com/libretro/mame2003-plus-libretro

## La tabla de juegos de MAME

`src/EmulaGames/Assets/mame_juegos.txt` (qué juegos conoce el núcleo, de qué `.zip` depende cada uno y cuáles son
BIOS) se sacó del núcleo de Android con `tools/sacar_juegos_mame.py` del repositorio de EmulaGames Android (ese
script lee un `.so` de Android, no una `.dll`). Se comprobó que vale para el núcleo de Windows: los nombres de los
6088 juegos de la tabla están dentro de `mame2003_plus_libretro.dll` (6084 tal cual; los otros 4 los comparte el
compilador con nombres más largos). Si se cambia el núcleo por una versión muy distinta, conviene volver a
comprobarlo.

## Las carátulas

No van dentro de la app. Cuando eliges un juego, la app busca primero una imagen tuya junto al juego (el mismo nombre
con `.png` o `.jpg`, o dentro de una carpeta `caratulas` o `covers`) y, si no hay, la baja de la colección pública de
libretro (https://github.com/libretro-thumbnails, carpeta `Named_Boxarts` de cada consola) y la guarda en
`%LOCALAPPDATA%\EmulaGames\caratulas`. Se puede apagar en el menú ⋮ («Buscar carátulas en internet»).

## Lo que NO se incluye

Ni juegos ni BIOS de consolas (tienen derechos). La BIOS de PlayStation, si la tienes, se pone en tu carpeta de
juegos y la app la reconoce sola.
