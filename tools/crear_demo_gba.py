#!/usr/bin/env python3
"""
Genera la ROM de demostracion de EmulaGames para Game Boy Advance:
app/src/main/assets/demo/demo-emulagames.gba

Programa propio (sin derechos de nadie) en codigo maquina ARM, con un ensamblador
minimo incluido aqui. Pinta en pantalla (modo 3, 240x160) un "mando" con las 10
teclas de la GBA en su sitio: cada una se ilumina de un color mientras se pulsa.
Sirve para comprobar que cada boton tactil de la app (incluidos L y R) llega al
juego. Ademas, una barra que avanza por la parte de abajo cuenta fotogramas:
si cargas una partida guardada, la barra vuelve a donde estaba al guardar.

Nota: la cabecera lleva el logotipo a cero, asi que SOLO vale para emuladores
(una GBA de verdad la rechazaria).

Uso:  python tools/crear_demo_gba.py
"""
import os
import sys

COND = {'eq': 0x0, 'ne': 0x1, 'cs': 0x2, 'cc': 0x3, 'ge': 0xA, 'lt': 0xB, 'al': 0xE}
OP = {'and': 0, 'eor': 1, 'sub': 2, 'add': 4, 'tst': 8, 'cmp': 10, 'orr': 12, 'mov': 13, 'bic': 14, 'mvn': 15}


def enc_imm(v):
    """Valor inmediato ARM: un byte rotado a la derecha un numero PAR de bits."""
    v &= 0xFFFFFFFF
    for rot in range(16):
        imm = ((v << (2 * rot)) | (v >> (32 - 2 * rot))) & 0xFFFFFFFF if rot else v
        if imm < 256:
            return rot, imm
    raise ValueError("no se puede codificar %#x como inmediato" % v)


class Arm:
    def __init__(self, org):
        self.org = org
        self.words = []
        self.labels = {}
        self.fix = []

    def pc(self):
        return self.org + 4 * len(self.words)

    def label(self, name):
        assert name not in self.labels, name
        self.labels[name] = self.pc()

    def w(self, v):
        self.words.append(v & 0xFFFFFFFF)

    def _dp_imm(self, op, cond, rd, rn, v, s=0):
        rot, imm = enc_imm(v)
        self.w((COND[cond] << 28) | (1 << 25) | (OP[op] << 21) | (s << 20) | (rn << 16) | (rd << 12) | (rot << 8) | imm)

    def _dp_reg(self, op, cond, rd, rn, rm, s=0, lsl=0):
        self.w((COND[cond] << 28) | (OP[op] << 21) | (s << 20) | (rn << 16) | (rd << 12) | (lsl << 7) | rm)

    # --- instrucciones ---
    def mov(self, rd, v, cond='al'):
        self._dp_imm('mov', cond, rd, 0, v)

    def mvn(self, rd, v, cond='al'):
        self._dp_imm('mvn', cond, rd, 0, v)

    def orr(self, rd, rn, v, cond='al'):
        self._dp_imm('orr', cond, rd, rn, v)

    def eor(self, rd, rn, v, cond='al'):
        self._dp_imm('eor', cond, rd, rn, v)

    def bic(self, rd, rn, v, cond='al'):
        self._dp_imm('bic', cond, rd, rn, v)

    def add(self, rd, rn, v, cond='al'):
        self._dp_imm('add', cond, rd, rn, v)

    def subs(self, rd, rn, v, cond='al'):
        self._dp_imm('sub', cond, rd, rn, v, s=1)

    def cmp(self, rn, v, cond='al'):
        self._dp_imm('cmp', cond, 0, rn, v, s=1)

    def tst(self, rn, v, cond='al'):
        self._dp_imm('tst', cond, 0, rn, v, s=1)

    def mov_r(self, rd, rm, lsl=0, cond='al'):
        self._dp_reg('mov', cond, rd, 0, rm, lsl=lsl)

    def add_r(self, rd, rn, rm, cond='al'):
        self._dp_reg('add', cond, rd, rn, rm)

    def cmp_r(self, rn, rm, cond='al'):
        self._dp_reg('cmp', cond, 0, rn, rm, s=1)

    def mvn_r(self, rd, rm, cond='al'):
        self._dp_reg('mvn', cond, rd, 0, rm)

    def mul(self, rd, rm, rs):
        assert rd != rm, "MUL: Rd y Rm no pueden ser el mismo registro en ARMv4"
        self.w(0xE0000090 | (rd << 16) | (rs << 8) | rm)

    def strh(self, rd, rn, off):
        self.w(0xE1C000B0 | (rn << 16) | (rd << 12) | ((off >> 4) << 8) | (off & 0xF))

    def strh_post(self, rd, rn, off):
        self.w(0xE0C000B0 | (rn << 16) | (rd << 12) | ((off >> 4) << 8) | (off & 0xF))

    def ldrh(self, rd, rn, off):
        self.w(0xE1D000B0 | (rn << 16) | (rd << 12) | ((off >> 4) << 8) | (off & 0xF))

    def b(self, label, cond='al', link=False):
        self.fix.append((len(self.words), label, cond, link))
        self.w(0)

    def ret(self):  # mov pc, lr
        self.w(0xE1A0F00E)

    # --- ayudas ---
    def load16(self, rd, value, cond='al'):
        """rd = valor de 16 bits con una o dos instrucciones (alto y bajo)."""
        hi, lo = value & 0xFF00, value & 0x00FF
        self.mov(rd, hi, cond)
        if lo:
            self.orr(rd, rd, lo, cond)

    def finish(self):
        for idx, label, cond, link in self.fix:
            addr = self.org + 4 * idx
            off = (self.labels[label] - (addr + 8)) >> 2
            assert -(1 << 23) <= off < (1 << 23)
            self.words[idx] = (COND[cond] << 28) | (0b101 << 25) | ((1 if link else 0) << 24) | (off & 0xFFFFFF)
        out = bytearray()
        for word in self.words:
            out += word.to_bytes(4, 'little')
        return bytes(out)


# Rectangulos de cada tecla: (bit de KEYINPUT, x, y, ancho, alto, color al pulsar BGR555)
KEYS = [
    (9, 8, 6, 48, 16, 0x7C1F),      # L
    (8, 184, 6, 48, 16, 0x01FF),    # R
    (6, 36, 40, 22, 22, 0x7FFF),    # arriba
    (5, 12, 64, 22, 22, 0x7FFF),    # izquierda
    (4, 60, 64, 22, 22, 0x7FFF),    # derecha
    (7, 36, 88, 22, 22, 0x7FFF),    # abajo
    (1, 150, 82, 26, 26, 0x03FF),   # B
    (0, 186, 64, 26, 26, 0x001F),   # A
    (2, 84, 128, 32, 12, 0x7FE0),   # Select
    (3, 124, 128, 32, 12, 0x03E0),  # Start
]
DARK = 0x2100

a = Arm(0x08000000 + 0xC0)

# ---- fill_rect: r0=x r1=y r2=ancho r3=alto r4=color (modifica r5..r8) ----
a.label('fill_rect')
a.mov(5, 240)
a.mul(6, 1, 5)                   # r6 = y * 240
a.add_r(6, 6, 0)                 # + x
a.mov_r(6, 6, lsl=1)             # * 2 (cada pixel son 2 bytes)
a.add(6, 6, 0x06000000)          # + direccion de la VRAM
a.label('fr_row')
a.mov_r(7, 2)                    # contador de columnas
a.mov_r(8, 6)                    # puntero
a.label('fr_col')
a.strh_post(4, 8, 2)
a.subs(7, 7, 1)
a.b('fr_col', 'ne')
a.add(6, 6, 480)                 # siguiente fila (240 pixeles * 2 bytes)
a.subs(3, 3, 1)
a.b('fr_row', 'ne')
a.ret()

# ---- programa principal ----
a.label('start')
a.mov(0, 0x04000000)             # registros de E/S
a.mov(1, 0x400)
a.orr(1, 1, 3)                   # DISPCNT = modo 3 + fondo 2
a.strh(1, 0, 0)
a.mov(0, 0); a.mov(1, 0); a.mov(2, 240); a.mov(3, 160); a.mov(4, 0)
a.b('fill_rect', link=True)      # pantalla en negro
a.mvn(9, 0)                      # r9 = teclas anteriores (todo 1s: obliga a dibujar la primera vez)
a.mov(11, 0)                     # r11 = posicion de la barra
a.load16(10, 0x03E0)             # r10 = color de la barra (verde)

a.label('main')
a.mov(0, 0x04000000)
a.label('vw')                    # espera al inicio del VBlank (VCOUNT = 160)
a.ldrh(1, 0, 6)
a.cmp(1, 160)
a.b('vw', 'ne')

a.mov(1, 0x04000000)
a.add(1, 1, 0x130)               # r1 = KEYINPUT
a.ldrh(12, 1, 0)
a.mvn_r(12, 12)                  # en KEYINPUT 0 = pulsada; asi 1 = pulsada
a.bic(12, 12, 0xFC00)            # solo los 10 bits de teclas
a.cmp_r(12, 9)
a.b('bar', 'eq')                 # sin cambios: solo la barra
a.mov_r(9, 12)
for bit, x, y, w, h, lit in KEYS:
    a.tst(12, 1 << bit)
    a.load16(4, DARK, 'eq')
    a.load16(4, lit, 'ne')
    a.mov(0, x); a.mov(1, y); a.mov(2, w); a.mov(3, h)
    a.b('fill_rect', link=True)

a.label('bar')                   # barra de fotogramas
a.mov_r(0, 11)
a.mov(1, 148); a.mov(2, 2); a.mov(3, 8)
a.mov_r(4, 10)
a.b('fill_rect', link=True)
a.add(11, 11, 2)
a.cmp(11, 240)
a.mov(11, 0, 'ge')
a.eor(10, 10, 0x7F00, 'ge')      # al dar la vuelta cambia de color (verde <-> azul)
a.eor(10, 10, 0x00E0, 'ge')

a.mov(0, 0x04000000)
a.label('vw2')                   # espera a salir del VBlank para no repetir fotograma
a.ldrh(1, 0, 6)
a.cmp(1, 160)
a.b('vw2', 'eq')
a.b('main')

CODE = a.finish()

# ---- cabecera de 192 bytes ----
rom = bytearray(4096)
entry = (0xE << 28) | (0b101 << 25) | (((a.labels['start'] - (0x08000000 + 8)) >> 2) & 0xFFFFFF)
rom[0:4] = entry.to_bytes(4, 'little')
rom[0xA0:0xA0 + 12] = b"EMULAGAMES\x00\x00"  # el titulo de la cabecera solo admite 12 caracteres
rom[0xAC:0xB0] = b"ENGA"
rom[0xB0:0xB2] = b"01"
rom[0xB2] = 0x96                       # marca fija que mGBA usa para reconocer una ROM de GBA
chk = 0
for i in range(0xA0, 0xBD):
    chk = (chk - rom[i]) & 0xFF
rom[0xBD] = (chk - 0x19) & 0xFF
rom[0xC0:0xC0 + len(CODE)] = CODE
assert 0xC0 + len(CODE) <= len(rom)

out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
    os.path.dirname(os.path.abspath(__file__)), "..", "app", "src", "main", "assets", "demo",
    "demo-emulagames.gba")
out = os.path.normpath(out)
os.makedirs(os.path.dirname(out), exist_ok=True)
with open(out, "wb") as f:
    f.write(rom)
print("ROM escrita en", out)
print("codigo: %d instrucciones (%d bytes)" % (len(CODE) // 4, len(CODE)))
