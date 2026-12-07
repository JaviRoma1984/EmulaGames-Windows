# EmulaGames Windows

La versión para Windows de [EmulaGames](https://github.com/JaviRoma1984/EmulaGames-Android): un solo `EmulaGames.exe`
que juega a Game Boy, Game Boy Color, Game Boy Advance, PlayStation, PSP, Mega Drive, recreativas (MAME) y NEO-GEO
con los mismos emuladores (núcleos libretro) que la app de Android, compilados para Windows de 64 bits.

No trae juegos ni BIOS: los pones tú en una carpeta y la app los reparte por consola.

## Cómo se usa

1. Abre `EmulaGames.exe` y elige tu carpeta de juegos (botón de arriba a la derecha o menú ⋮). La app mira también las
   subcarpetas y vuelve a mirar sola cuando vuelves a la ventana.
2. **Menú de consolas en horizontal**: cada consola es una tarjeta con su dibujo. Te mueves con ← →, la rueda del
   ratón, las flechas de los lados, o la cruceta / LB / RB del mando. Las tarjetas caben enteras: el carrusel se
   ajusta al ancho de la ventana y las flechas quedan fuera.
3. **Intro** (o clic en la del centro, o (A) en el mando) abre la **página de juegos** de esa consola, a pantalla
   completa: la lista a la izquierda y, a la derecha, la **carátula** del juego elegido con «Jugar» y «Favorito».
   Con ← → pasas a la consola de al lado sin volver al menú; Esc o «‹ Consolas» vuelve.
4. Intro, doble clic o (A) juega. Esc sale del juego (la partida se guarda sola y al volver sigue donde la dejaste,
   salvo en MAME y NEO-GEO, que son recreativas).

Durante la partida: **Esc** salir · **F1** controles · **F2** reiniciar · **F3** silencio · **F4** avance rápido ×2 ·
**F5** pausa · **F11** (o Alt+Intro) pantalla completa. Al mover el ratón sale la barra de arriba con lo mismo y el
menú ⋮ (colores de la Game Boy, filtro de imagen nítida / suave / LCD, dos jugadores...).

Favoritos: **F** (o mantener pulsado el juego 3 s, o (Y) en el mando) lo sube al principio de la lista.

### Teclado y mando

Teclado de serie: cruceta con las flechas, **Z X A S** (los cuatro botones), **Q W** (L R), **E R** (L2 R2),
**Intro** Start y **Mayús dcha.** Select. Mando de Xbox (o compatible XInput): los botones van por posición, como en la
app de Android. En **F1 · Controles** se puede cambiar cualquier tecla o botón por consola y volver a lo de serie.

**Mandos USB genéricos** (los que Windows llama «dispositivo de juego compatible con HID», como los DragonRise de
estilo PlayStation o Super Nintendo): también valen, hasta 4 además de los de Xbox. Sus botones se toman como los de un
mando de PlayStation y se pasan al de Xbox por posición: ✕ (abajo) = (A), ○ = (B), □ = (X), △ = (Y), L1/R1 = LB/RB,
L2/R2 = LT/RT, Select = Back. Si en tu mando algún botón no cae donde debe, se cambia en **F1 · Controles**.

**Dos jugadores** (PlayStation, Mega Drive, MAME y NEO-GEO): con dos mandos, el primero conectado maneja al jugador 1
y el segundo al jugador 2 (primero los de Xbox y luego los USB genéricos). Dos mandos USB iguales, del mismo modelo, no
se confunden: cada uno se queda con su jugador mientras siga enchufado, y al enchufar o quitar uno en plena partida
sale un aviso de quién es quién. En el menú ⋮ de la partida se puede jugar a uno o intercambiar los mandos (J1 ⇄ J2).
Los mandos USB solo se vuelven a buscar cuando Windows avisa de que se ha enchufado algo: buscarlos todo el rato daba
un pequeño tirón cada 2 segundos.

| Consola | Botones (teclado / mando de Xbox) |
|---|---|
| Game Boy y Color | A = X / (B) · B = Z / (A) |
| Game Boy Advance | además L = Q / LB · R = W / RB |
| PlayStation y PSP | △ ○ ✕ □ por posición, L1 L2 R1 R2 y las palancas |
| Mega Drive | A = A / (X) · B = Z / (A) · C = X / (B) · X = Q / LB · Y = S / (Y) · Z = W / RB · Mode = Mayús dcha. / Back (mando de 6 botones) |
| MAME | botones 1–6, moneda = Mayús dcha. / Back |
| NEO-GEO | A B C D = Z X A S / (A) (B) (X) (Y), moneda = Mayús dcha. / Back |

Los Joy-Con de la Switch no se reconocen todavía: para usarlos hace falta un programa que los convierta en mando de Xbox.

## Consolas y archivos

| Consola | Archivos | Emulador |
|---|---|---|
| Game Boy | `.gb` | mGBA |
| Game Boy Color | `.gbc` | mGBA |
| Game Boy Advance | `.gba` | mGBA |
| PlayStation | `.cue` + `.bin`, `.chd`, `.iso`, `.pbp` (mira dentro para no confundirlos con los de PSP) | PCSX ReARMed |
| PSP | `.iso`, `.cso`, `.pbp` | PPSSPP |
| Mega Drive | `.md`, `.gen`, `.smd`, `.bin` (con la cabecera de Sega; un `README.md` de texto no cuenta) y esos mismos dentro de un `.zip` | Genesis Plus GX |
| MAME | `.zip` (romsets de MAME 2003-Plus; la lista dice qué le falta a cada uno) | MAME 2003-Plus |
| NEO-GEO | `.zip` de juegos de Neo Geo, con la BIOS `neogeo.zip` en la misma carpeta | MAME 2003-Plus |

Un `.zip` es de Mega Drive si lleva un solo cartucho dentro; si es un romset de Neo Geo va a la NEO-GEO; el resto, a
MAME. La BIOS de PlayStation, si la tienes, se pone en la carpeta de juegos y la app la reconoce sola.

## Carátulas

Al elegir un juego, la app busca primero una imagen tuya al lado del juego (mismo nombre con `.png` o `.jpg`, o en una
carpeta `caratulas` o `covers`). Si no hay, la baja de la colección pública de libretro
([libretro-thumbnails](https://github.com/libretro-thumbnails), las fotos de las cajas) buscando el nombre más
parecido y la región (España, Europa, Mundo, EE. UU., Japón) y la guarda para no volver a bajarla. Se apaga en el menú
⋮ («Buscar carátulas en internet»). Sin carátula se ve el dibujo de la consola.

## Dónde guarda las cosas

| Qué | Dónde |
|---|---|
| Ajustes, lista de juegos y favoritos | `%APPDATA%\EmulaGames\ajustes.json` y `biblioteca.json` |
| Partidas (autoguardado y pila del cartucho) | `%APPDATA%\EmulaGames\Partidas` |
| Emuladores, carátulas, caché y registro | `%LOCALAPPDATA%\EmulaGames` (`registro.txt` dice qué pasó si algo falla) |

Si el emulador se cae en mitad de un juego, al volver a abrir la app sale un aviso con el nombre del juego y
«Reintentar ahora».

## Cómo está hecha

- C# con .NET 10 y WPF. El «frontend» libretro está escrito a mano (`src/EmulaGames/Libretro`): carga la `.dll` del
  núcleo, le da imagen (también OpenGL para la PSP), sonido (waveOut), teclado, mandos XInput y mandos USB genéricos (winmm).
- Los núcleos van **dentro del `.exe`** y se copian a `%LOCALAPPDATA%\EmulaGames\nucleos` la primera vez. De dónde
  salen y sus licencias: [cores/LEEME.md](cores/LEEME.md).
- Los dibujos de las consolas son vectoriales y hechos para la app (`UI/ConsoleArt.cs`), sin fotos.
- Pruebas automáticas en `tests/EmulaGames.Tests` (nombres, discos, MAME, mandos, registro, carátulas, Mega Drive y
  partidas de verdad con cada núcleo).

## Compilar

Hace falta el SDK de .NET 10.

```powershell
dotnet test EmulaGames.sln
```

```powershell
dotnet publish src/EmulaGames -c Release -o publicar
```

`publicar\EmulaGames.exe` es la app entera (un solo archivo, no hace falta instalar .NET).

## Licencias de terceros

La app es GPL-3.0 ([LICENSE](LICENSE)). mGBA es MPL-2.0; PCSX ReARMed y PPSSPP, GPL-2.0; Genesis Plus GX y MAME
2003-Plus tienen licencias de uso **no comercial**. Las carátulas son de la colección de libretro-thumbnails.

## Fases

✅ = lo has dado por bueno · 🟡 = hecho sin tu visto bueno todavía.

| Fase | Qué incluye | Estado |
|---|---|---|
| F1 | Proyecto base: app de Windows en un solo `.exe` con los núcleos de Android compilados para Windows (mGBA, PCSX ReARMed, PPSSPP, MAME 2003-Plus) | 🟡 |
| F2 | Menú de consolas en horizontal (carrusel) con teclado, ratón, rueda y mando | 🟡 |
| F3 | Dibujo de cada consola en su tarjeta | 🟡 |
| F4 | Flechas del carrusel fuera de las tarjetas, y ancho del carrusel ajustado para que ninguna consola salga cortada | 🟡 (lo vi en capturas a varios tamaños) |
| F5 | Carpeta de juegos: elegirla, abrirla en el explorador y repartir los juegos por consola | 🟡 (probado con tu carpeta «Juegos Emulador») |
| F6 | Página de juegos a pantalla completa: lista a la izquierda y carátula a la derecha (tuya o de libretro-thumbnails), con cambio de consola sin volver al menú | 🟡 (visto con tus juegos de Mega Drive y MAME) |
| F7 | Pantalla de juego: imagen a su proporción, filtros nítida / suave / LCD, barra de arriba que se esconde, pausa, silencio, avance rápido, pantalla completa | 🟡 |
| F8 | Partidas: autoguardado al salir y pila del cartucho; continuar donde lo dejaste | 🟡 (probado con la demo de Game Boy Color) |
| F9 | Teclado y mando de Xbox, y «Controles» para cambiar teclas y botones por consola | 🟡 |
| F10 | Favoritos (F, mantener 3 s o (Y)) | 🟡 |
| F11 | PlayStation | 🟡 (el núcleo carga; sin probar con un juego de verdad) |
| F12 | PSP | 🟡 (el núcleo carga; sin probar con un juego de verdad) |
| F13 | Mega Drive (Genesis Plus GX) después de la PSP: `.md .gen .smd .bin` y `.zip`, mando de 6 botones | 🟡 (prueba automática con un cartucho fabricado; tus juegos salen con carátula y uno se abrió en la app) |
| F14 | MAME: romsets `.zip`, BIOS fuera de la lista y aviso de lo que falta | 🟡 (tus 6 juegos salen con carátula; sin jugar) |
| F15 | NEO-GEO después de MAME (mismo núcleo, juegos que dependen de `neogeo.zip`), con su dibujo y botones A B C D | 🟡 (sin juegos de Neo Geo en tu carpeta) |
| F16 | Aviso de caída del emulador con «Reintentar ahora» | 🟡 |
| F17 | Demos propias de Game Boy, Color y Advance para probar sin juegos | 🟡 |
| F18 | Subir a GitHub (JaviRoma1984/EmulaGames-Windows) | 🟡 (subido el 08-12-2026, commit 2401b61, a tu orden; cada subida nueva, cuando la pidas) |
| F19 | Carátulas más rápidas: la del juego elegido pasa delante y las de la consola abierta se bajan de fondo, 3 a la vez; nombres con números romanos y subtítulos | 🟡 (instalado) |
| F20 | Los CD que no son de PlayStation (datos en MODE1, como los Metal Slug de NEO-GEO CD) ya no salen en la PlayStation | 🟡 (instalado) |
| F21 | Mandos USB genéricos (DirectInput/HID, como tu «Generic USB Joystick» DragonRise) en menús y juegos, con los botones por posición | 🟡 (tu mando se reconoce; falta que lo pruebes jugando) |
| F22 | Hasta 2 mandos USB iguales a dobles: el 1.º es J1 y el 2.º J2, cada uno se queda con su jugador, aviso al enchufar o quitar uno, sin tirones por buscar mandos | 🟡 (probado con tu mando y con pruebas; falta jugar a dobles con dos) |
