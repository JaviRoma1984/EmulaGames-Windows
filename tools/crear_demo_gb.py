#!/usr/bin/env python3
"""
Genera la ROM de demostracion de EmulaGames para Game Boy:
app/src/main/assets/demo/demo-emulagames.gb

Es un programa propio (sin derechos de nadie) escrito en codigo maquina de la
Game Boy (Sharp LR35902) con un ensamblador minimo incluido aqui. Sirve para
probar la app sin ningun juego comercial:

  - Cruceta  : mueve una pelota por la pantalla.
  - A        : suma 1 al contador (pita agudo).
  - B        : suma 10 al contador (pita grave).
  - Select   : suma 100 al contador.
  - Start    : pone el contador a cero.
  - El contador se guarda en la "bateria" del cartucho (MBC1+RAM+BATTERY), asi
    que se conserva al cerrar la app: sirve para probar el guardado del juego.
  - Abajo hay ocho casillas (derecha, izquierda, arriba, abajo, A, B, Select,
    Start) que se rellenan cuando se pulsa cada boton: sirven para comprobar que
    cada boton tactil llega al juego.

Uso:  python tools/crear_demo_gb.py
"""
import os
import sys

# ----------------------------------------------------------------------------
# Mini ensamblador LR35902
# ----------------------------------------------------------------------------
R = {'b': 0, 'c': 1, 'd': 2, 'e': 3, 'h': 4, 'l': 5, '(hl)': 6, 'a': 7}
RR_LD = {'bc': 0x01, 'de': 0x11, 'hl': 0x21, 'sp': 0x31}
RR_INC = {'bc': 0x03, 'de': 0x13, 'hl': 0x23, 'sp': 0x33}
RR_DEC = {'bc': 0x0B, 'de': 0x1B, 'hl': 0x2B, 'sp': 0x3B}
JR_OP = {None: 0x18, 'nz': 0x20, 'z': 0x28, 'nc': 0x30, 'c': 0x38}


class Asm:
    def __init__(self, org):
        self.org = org
        self.buf = bytearray()
        self.labels = {}
        self.fix = []  # (posicion, tipo, etiqueta)

    def pc(self):
        return self.org + len(self.buf)

    def label(self, name):
        assert name not in self.labels, "etiqueta repetida: " + name
        self.labels[name] = self.pc()

    def emit(self, *bs):
        self.buf.extend(bs)

    def _addr16(self, v):
        if isinstance(v, str):
            self.fix.append((len(self.buf), 'abs', v))
            self.emit(0, 0)
        else:
            self.emit(v & 0xFF, (v >> 8) & 0xFF)

    # --- cargas ---
    def ld_r_n(self, r, n):
        self.emit(0x06 | (R[r] << 3), n & 0xFF)

    def ld_r_r(self, d, s):
        assert not (d == '(hl)' and s == '(hl)')
        self.emit(0x40 | (R[d] << 3) | R[s])

    def ld_rr_nn(self, rr, nn):
        self.emit(RR_LD[rr])
        self._addr16(nn)

    def ld_a_hl(self):
        self.emit(0x7E)

    def ld_hl_a(self):
        self.emit(0x77)

    def ld_a_hli(self):
        self.emit(0x2A)

    def ld_hli_a(self):
        self.emit(0x22)

    def ld_de_a(self):
        self.emit(0x12)

    def ld_a_nn(self, addr):
        self.emit(0xFA)
        self._addr16(addr)

    def ld_nn_a(self, addr):
        self.emit(0xEA)
        self._addr16(addr)

    def ldh_a_n(self, addr):
        assert 0xFF00 <= addr <= 0xFFFF
        self.emit(0xF0, addr & 0xFF)

    def ldh_n_a(self, addr):
        assert 0xFF00 <= addr <= 0xFFFF
        self.emit(0xE0, addr & 0xFF)

    # --- aritmetica ---
    def inc_r(self, r):
        self.emit(0x04 | (R[r] << 3))

    def dec_r(self, r):
        self.emit(0x05 | (R[r] << 3))

    def inc_rr(self, rr):
        self.emit(RR_INC[rr])

    def dec_rr(self, rr):
        self.emit(RR_DEC[rr])

    def add_n(self, n):
        self.emit(0xC6, n & 0xFF)

    def sub_n(self, n):
        self.emit(0xD6, n & 0xFF)

    def and_n(self, n):
        self.emit(0xE6, n & 0xFF)

    def cp_n(self, n):
        self.emit(0xFE, n & 0xFF)

    def and_r(self, r):
        self.emit(0xA0 | R[r])

    def xor_r(self, r):
        self.emit(0xA8 | R[r])

    def or_r(self, r):
        self.emit(0xB0 | R[r])

    def cpl(self):
        self.emit(0x2F)

    # --- bits ---
    def bit(self, n, r):
        self.emit(0xCB, 0x40 | (n << 3) | R[r])

    def swap(self, r):
        self.emit(0xCB, 0x30 | R[r])

    def srl(self, r):
        self.emit(0xCB, 0x38 | R[r])

    # --- saltos ---
    def jr(self, cond, label):
        self.emit(JR_OP[cond])
        self.fix.append((len(self.buf), 'rel', label))
        self.emit(0)

    def jp(self, label):
        self.emit(0xC3)
        self._addr16(label)

    def call(self, label):
        self.emit(0xCD)
        self._addr16(label)

    def ret(self):
        self.emit(0xC9)

    def ret_z(self):
        self.emit(0xC8)

    def di(self):
        self.emit(0xF3)

    def finish(self):
        for pos, kind, name in self.fix:
            target = self.labels[name]
            if kind == 'abs':
                self.buf[pos] = target & 0xFF
                self.buf[pos + 1] = (target >> 8) & 0xFF
            else:
                rel = target - (self.org + pos + 1)
                assert -128 <= rel <= 127, "salto relativo fuera de rango hacia " + name
                self.buf[pos] = rel & 0xFF
        return bytes(self.buf)


# ----------------------------------------------------------------------------
# Graficos: fuente 5x7, bola, casillas
# ----------------------------------------------------------------------------
FONT = {
    'A': ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    'B': ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    'C': ["01110", "10001", "10000", "10000", "10000", "10001", "01110"],
    'D': ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    'E': ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    'G': ["01110", "10001", "10000", "10111", "10001", "10001", "01111"],
    'I': ["01110", "00100", "00100", "00100", "00100", "00100", "01110"],
    'J': ["00111", "00010", "00010", "00010", "00010", "10010", "01100"],
    'L': ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    'M': ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    'N': ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    'O': ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    'R': ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    'S': ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    'T': ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    'U': ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    '0': ["01110", "10001", "10011", "10101", "11001", "10001", "01110"],
    '1': ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    '2': ["01110", "10001", "00001", "00010", "00100", "01000", "11111"],
    '3': ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    '4': ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    '5': ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
    '6': ["00110", "01000", "10000", "11110", "10001", "10001", "01110"],
    '7': ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    '8': ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    '9': ["01110", "10001", "10001", "01111", "00001", "00010", "01100"],
}
LETTERS = "ABCDEGIJLMNORSTU"


def tile_from_rows(rows):
    """8 filas de 8 caracteres ('.' = 0, '1'..'3' = color) -> 16 bytes en formato 2bpp."""
    assert len(rows) == 8 and all(len(r) == 8 for r in rows), rows
    out = bytearray()
    for row in rows:
        lo = hi = 0
        for i, ch in enumerate(row):
            v = 0 if ch == '.' else int(ch)
            lo |= (v & 1) << (7 - i)
            hi |= ((v >> 1) & 1) << (7 - i)
        out += bytes([lo, hi])
    return bytes(out)


def glyph_tile(g):
    rows = ["." + "".join('3' if c == '1' else '.' for c in r) + ".." for r in g]
    rows.append("........")
    return tile_from_rows(rows)


BLANK = tile_from_rows(["........"] * 8)
SPRITE = tile_from_rows([
    "..3333..",
    ".322223.",
    "32211223",
    "32122223",
    "32222223",
    "32222223",
    ".322223.",
    "..3333..",
])
BOX_OFF = tile_from_rows(["33333333"] + ["3......3"] * 6 + ["33333333"])
BOX_ON = tile_from_rows(["33333333"] * 8)
RULE = tile_from_rows(["........"] * 3 + ["33333333"] * 2 + ["........"] * 3)

tiles = [BLANK]
for d in "0123456789":
    tiles.append(glyph_tile(FONT[d]))              # tiles 1..10
for ch in LETTERS:
    tiles.append(glyph_tile(FONT[ch]))             # tiles 11..25
T_SPRITE = len(tiles); tiles.append(SPRITE)
T_BOX = len(tiles); tiles.append(BOX_OFF)
T_BOXON = len(tiles); tiles.append(BOX_ON)         # = T_BOX + 1 (lo usa el codigo)
T_RULE = len(tiles); tiles.append(RULE)
assert T_BOXON == T_BOX + 1
TILE_BYTES = b"".join(tiles)


def char_tile(c):
    if c == ' ':
        return 0
    if c.isdigit():
        return 1 + int(c)
    return 11 + LETTERS.index(c)


# Mapa de fondo visible: 20 x 18 casillas.
screen = [[0] * 20 for _ in range(18)]


def put(row, col, text):
    for i, ch in enumerate(text):
        screen[row][col + i] = char_tile(ch)


def center(row, text):
    put(row, (20 - len(text)) // 2, text)


center(1, "EMULAGAMES")
for c in range(3, 17):
    screen[2][c] = T_RULE
center(4, "CONTADOR")
put(6, 8, "000")                      # el programa lo reescribe cada fotograma
center(8, "A SUMA 1")
center(10, "B SUMA 10")
center(12, "SEL SUMA 100")
center(14, "STA A CERO")
for i, ch in enumerate("RLUDABST"):  # etiquetas de las casillas (derecha, izquierda, arriba, abajo, A, B, Select, Start)
    screen[16][6 + i] = char_tile(ch)
for i in range(8):
    screen[17][6 + i] = T_BOX
MAP_BYTES = bytes(v for row in screen for v in row)

# ----------------------------------------------------------------------------
# Programa
# ----------------------------------------------------------------------------
HRAM_PREV, HRAM_PX, HRAM_PY = 0xFF80, 0xFF81, 0xFF82
BG_DIGITS = 0x9800 + 32 * 6 + 8      # fila 6, columna 8
BG_BOXES = 0x9800 + 32 * 17 + 6      # fila 17, columna 6

a = Asm(0x0150)

# --- arranque ---
a.di()
a.ld_rr_nn('sp', 0xFFFE)
a.ld_r_n('a', 0x0A); a.ld_nn_a(0x0000)          # activa la RAM del cartucho (MBC1)
a.ld_r_n('a', 0x80); a.ldh_n_a(0xFF26)          # NR52: sonido encendido
a.ld_r_n('a', 0x77); a.ldh_n_a(0xFF24)          # NR50: volumen
a.ld_r_n('a', 0xFF); a.ldh_n_a(0xFF25)          # NR51: todos los canales a ambos lados
a.label('wvb0')                                  # espera al VBlank para apagar la LCD sin riesgo
a.ldh_a_n(0xFF44); a.cp_n(144); a.jr('c', 'wvb0')
a.xor_r('a'); a.ldh_n_a(0xFF40)                 # LCD apagada
a.ld_r_n('a', 0xE4); a.ldh_n_a(0xFF47); a.ldh_n_a(0xFF48)   # paletas BG y sprites
a.xor_r('a'); a.ldh_n_a(0xFF42); a.ldh_n_a(0xFF43)          # scroll a 0

a.ld_rr_nn('hl', 'tiles'); a.ld_rr_nn('de', 0x8000); a.ld_rr_nn('bc', len(TILE_BYTES))
a.label('cp_tiles')                              # copia los tiles a la VRAM
a.ld_a_hli(); a.ld_de_a(); a.inc_rr('de'); a.dec_rr('bc')
a.ld_r_r('a', 'b'); a.or_r('c'); a.jr('nz', 'cp_tiles')

a.ld_rr_nn('hl', 0x9800); a.ld_rr_nn('bc', 0x0400)
a.label('clr_map')                               # limpia el mapa de fondo
a.xor_r('a'); a.ld_hli_a(); a.dec_rr('bc')
a.ld_r_r('a', 'b'); a.or_r('c'); a.jr('nz', 'clr_map')

a.ld_rr_nn('hl', 'map'); a.ld_rr_nn('de', 0x9800); a.ld_r_n('b', 18)
a.label('map_row')                               # copia el mapa visible (20 x 18)
a.ld_r_n('c', 20)
a.label('map_col')
a.ld_a_hli(); a.ld_de_a(); a.inc_rr('de'); a.dec_r('c'); a.jr('nz', 'map_col')
a.ld_r_r('a', 'e'); a.add_n(12); a.ld_r_r('e', 'a'); a.jr('nc', 'map_nc'); a.inc_r('d')
a.label('map_nc')
a.dec_r('b'); a.jr('nz', 'map_row')

a.ld_rr_nn('hl', 0xFE00); a.ld_r_n('b', 160); a.xor_r('a')
a.label('clr_oam')                               # limpia la memoria de sprites
a.ld_hli_a(); a.dec_r('b'); a.jr('nz', 'clr_oam')

a.ld_r_n('a', 76); a.ldh_n_a(HRAM_PX)
a.ld_r_n('a', 88); a.ldh_n_a(HRAM_PY)
a.xor_r('a'); a.ldh_n_a(HRAM_PREV)

# Primera vez: el contador de la bateria no existe, se crea a cero con una marca.
a.ld_a_nn(0xA003); a.cp_n(0x4A); a.jr('nz', 'sram_init')
a.ld_a_nn(0xA004); a.cp_n(0x56); a.jr('z', 'sram_ok')
a.label('sram_init')
a.ld_rr_nn('hl', 0xA000); a.xor_r('a'); a.ld_hli_a(); a.ld_hli_a(); a.ld_hli_a()
a.ld_r_n('a', 0x4A); a.ld_hli_a(); a.ld_r_n('a', 0x56); a.ld_hl_a()
a.label('sram_ok')

a.ld_r_n('a', 0x93); a.ldh_n_a(0xFF40)          # LCD + fondo + sprites, tiles en 0x8000

# --- bucle principal: una vuelta por fotograma ---
a.label('main')
a.label('wvb')
a.ldh_a_n(0xFF44); a.cp_n(144); a.jr('c', 'wvb')            # espera al VBlank (se puede escribir en VRAM/OAM)
a.call('read_pad')                                           # B = botones: bit0 der, 1 izq, 2 arr, 3 abj, 4 A, 5 B, 6 Sel, 7 Sta
a.ldh_a_n(HRAM_PREV); a.cpl(); a.and_r('b'); a.ld_r_r('c', 'a')   # C = botones recien pulsados
a.ld_r_r('a', 'b'); a.ldh_n_a(HRAM_PREV)

a.bit(4, 'c'); a.jr('z', 'no_a');   a.call('inc_ones'); a.call('beep_a'); a.label('no_a')
a.bit(5, 'c'); a.jr('z', 'no_b');   a.call('inc_tens'); a.call('beep_b'); a.label('no_b')
a.bit(6, 'c'); a.jr('z', 'no_sel'); a.call('inc_hund'); a.label('no_sel')
a.bit(7, 'c'); a.jr('z', 'no_sta'); a.call('reset_cnt'); a.label('no_sta')

# mueve la bola 2 pixeles por fotograma, sin salirse de la pantalla
a.bit(0, 'b'); a.jr('z', 'no_r')
a.ldh_a_n(HRAM_PX); a.cp_n(160); a.jr('nc', 'no_r'); a.add_n(2); a.ldh_n_a(HRAM_PX)
a.label('no_r')
a.bit(1, 'b'); a.jr('z', 'no_l')
a.ldh_a_n(HRAM_PX); a.cp_n(9); a.jr('c', 'no_l'); a.sub_n(2); a.ldh_n_a(HRAM_PX)
a.label('no_l')
a.bit(2, 'b'); a.jr('z', 'no_u')
a.ldh_a_n(HRAM_PY); a.cp_n(17); a.jr('c', 'no_u'); a.sub_n(2); a.ldh_n_a(HRAM_PY)
a.label('no_u')
a.bit(3, 'b'); a.jr('z', 'no_d')
a.ldh_a_n(HRAM_PY); a.cp_n(152); a.jr('nc', 'no_d'); a.add_n(2); a.ldh_n_a(HRAM_PY)
a.label('no_d')

# dibuja: sprite en OAM
a.ld_rr_nn('hl', 0xFE00)
a.ldh_a_n(HRAM_PY); a.ld_hli_a()
a.ldh_a_n(HRAM_PX); a.ld_hli_a()
a.ld_r_n('a', T_SPRITE); a.ld_hli_a()
a.xor_r('a'); a.ld_hl_a()
# dibuja: las tres cifras del contador (tile = cifra + 1)
a.ld_rr_nn('hl', BG_DIGITS)
a.ld_a_nn(0xA000); a.inc_r('a'); a.ld_hli_a()
a.ld_a_nn(0xA001); a.inc_r('a'); a.ld_hli_a()
a.ld_a_nn(0xA002); a.inc_r('a'); a.ld_hl_a()
# dibuja: las ocho casillas de botones
a.ld_rr_nn('hl', BG_BOXES)
a.ld_r_r('e', 'b'); a.ld_r_n('d', 8)
a.label('ind')
a.ld_r_r('a', 'e'); a.and_n(1); a.add_n(T_BOX); a.ld_hli_a(); a.srl('e'); a.dec_r('d'); a.jr('nz', 'ind')

a.label('wnv')                                   # espera a que acabe el VBlank y vuelve a empezar
a.ldh_a_n(0xFF44); a.cp_n(144); a.jr('nc', 'wnv')
a.jp('main')

# --- subrutinas ---
a.label('read_pad')
a.ld_r_n('a', 0x20); a.ldh_n_a(0xFF00)
for _ in range(4):
    a.ldh_a_n(0xFF00)
a.cpl(); a.and_n(0x0F); a.ld_r_r('b', 'a')
a.ld_r_n('a', 0x10); a.ldh_n_a(0xFF00)
for _ in range(4):
    a.ldh_a_n(0xFF00)
a.cpl(); a.and_n(0x0F); a.swap('a'); a.or_r('b'); a.ld_r_r('b', 'a')
a.ld_r_n('a', 0x30); a.ldh_n_a(0xFF00)
a.ret()

a.label('inc_ones'); a.ld_rr_nn('hl', 0xA002); a.jr(None, 'inc_digit')
a.label('inc_tens'); a.ld_rr_nn('hl', 0xA001); a.jr(None, 'inc_digit')
a.label('inc_hund'); a.ld_rr_nn('hl', 0xA000)
a.label('inc_digit')
a.ld_a_hl(); a.inc_r('a'); a.cp_n(10); a.jr('nc', 'digit_wrap'); a.ld_hl_a(); a.ret()
a.label('digit_wrap')                            # pasa de 9 a 0 y lleva 1 a la cifra de la izquierda
a.xor_r('a'); a.ld_hl_a()
a.ld_r_r('a', 'l'); a.or_r('a'); a.ret_z()
a.dec_rr('hl'); a.jr(None, 'inc_digit')

a.label('reset_cnt')
a.ld_rr_nn('hl', 0xA000); a.xor_r('a'); a.ld_hli_a(); a.ld_hli_a(); a.ld_hl_a(); a.ret()

a.label('beep_a'); a.ld_r_n('d', 0xC0); a.jr(None, 'beep')
a.label('beep_b'); a.ld_r_n('d', 0x00)
a.label('beep')                                  # pitido corto en el canal 1 (la frecuencia baja viene en D)
a.xor_r('a'); a.ldh_n_a(0xFF10)
a.ld_r_n('a', 0x80); a.ldh_n_a(0xFF11)
a.ld_r_n('a', 0xA1); a.ldh_n_a(0xFF12)
a.ld_r_r('a', 'd'); a.ldh_n_a(0xFF13)
a.ld_r_n('a', 0x87); a.ldh_n_a(0xFF14)
a.ret()

a.label('tiles'); a.buf.extend(TILE_BYTES)
a.label('map'); a.buf.extend(MAP_BYTES)
CODE = a.finish()

# ----------------------------------------------------------------------------
# Cabecera y ROM de 32 KB
# ----------------------------------------------------------------------------
LOGO = bytes.fromhex(
    "CEED6666CC0D000B03730083000C000D0008111F8889000EDCCC6EE6DDDDD999"
    "BBBB67636E0EECCCDDDC999FBBB9333E"
)
assert len(LOGO) == 48

rom = bytearray(0x8000)
rom[0x100:0x104] = bytes([0x00, 0xC3, 0x50, 0x01])          # nop ; jp 0x0150
rom[0x104:0x134] = LOGO
title = b"EMULAGAMES"
rom[0x134:0x134 + len(title)] = title
rom[0x143] = 0x00        # solo Game Boy (sin modo color)
rom[0x146] = 0x00        # sin Super Game Boy
rom[0x147] = 0x03        # MBC1 + RAM + bateria
rom[0x148] = 0x00        # 32 KB de ROM
rom[0x149] = 0x02        # 8 KB de RAM
rom[0x14A] = 0x01        # destino: fuera de Japon
rom[0x14B] = 0x00
rom[0x14C] = 0x00
chk = 0
for i in range(0x134, 0x14D):
    chk = (chk - rom[i] - 1) & 0xFF
rom[0x14D] = chk
assert 0x150 + len(CODE) <= 0x8000
rom[0x150:0x150 + len(CODE)] = CODE
total = sum(rom) & 0xFFFF
rom[0x14E] = total >> 8
rom[0x14F] = total & 0xFF

out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
    os.path.dirname(os.path.abspath(__file__)), "..", "app", "src", "main", "assets", "demo",
    "demo-emulagames.gb")
out = os.path.normpath(out)
os.makedirs(os.path.dirname(out), exist_ok=True)
with open(out, "wb") as f:
    f.write(rom)
print("ROM escrita en", out)
print("codigo: %d bytes, tiles: %d, mapa: %d, etiquetas: %d" % (
    len(CODE) - len(TILE_BYTES) - len(MAP_BYTES), len(TILE_BYTES), len(MAP_BYTES), len(a.labels)))
