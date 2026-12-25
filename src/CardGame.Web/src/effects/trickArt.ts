import { paper } from './textures'

// Painted once per renderer. Draw at a generous resolution for the close
// passes, without reading back pixels or creating canvases during a frame.
function band(c: CanvasRenderingContext2D, top: number, bottom: number, colors: string[]) {
  const gradient = c.createLinearGradient(0, top, 0, bottom)
  colors.forEach((color, i) => gradient.addColorStop(i / (colors.length - 1), color))
  return gradient
}

function plate(c: CanvasRenderingContext2D, outline: string, fill: string | CanvasGradient,
  border = '#1f130e', width = 4) {
  const path = new Path2D(outline)
  if (width) {
    c.strokeStyle = border
    c.lineWidth = width
    c.stroke(path)
  }
  c.fillStyle = fill
  c.fill(path)
}

const bronze = ['#ffefb4','#ba6b27','#68300d','#f8c166','#774319','#311817','#cf8733','#ffed99']

// A double-edged jian. The ridge runs continuously to the point so that a
// separate travelling highlight can meet that of the opposing blade.
export function duelSword() {
  const c = paper(768, 176)
  c.lineJoin = 'round'
  const brass = band(c, 29, 147, bronze)
  const steel = band(c, 58, 118, ['#feffff','#a7c7dc','#e4f3f6','#566e85','#283e58','#a1b1c0','#ffffff'])
  plate(c, 'M190 57 L647 67 L705 72 L763 88 L705 104 L647 109 L190 119 Z', steel, '#140f16', 9)
  plate(c, 'M214 77 L650 79 L756 88 L650 97 L214 99 Z', '#334559', '#f6fcff', 2)
  plate(c, 'M212 85 L747 88 L212 92 Z', '#bcd9e8', '', 0)
  plate(c, 'M203 60 L685 71 L468 71 L203 67 Z', '#ffffff', '', 0)
  plate(c, 'M222 115 L698 102 L460 113 Z', '#f6ffff', '', 0)
  plate(c, 'M8 85 L32 57 L54 68 L175 69 L199 88 L175 107 L54 108 L32 119 L8 94 Z', brass, '#1c0f0a', 8)
  plate(c, 'M53 72 H165 V104 H53 Z', band(c, 72, 104, ['#230d0d','#903023','#39100d']))
  for (let i = 58; i < 161; i += 16) {
    c.strokeStyle = '#f8c981'
    c.lineWidth = 3
    c.stroke(new Path2D('M' + i + ' 73 l12 15 -12 15'))
  }
  for (const side of [1,-1]) {
    c.save()
    c.translate(0,88)
    c.scale(1,side)
    plate(c, 'M164 1 Q168 -50 136 -74 Q182 -80 209 -51 L246 -54 L218 -23 L270 0 Z', brass, '#241213', 8)
    plate(c, 'M169 -63 Q190 -56 207 -36 L226 -44 L203 -21 Z', '#472320', '#ffdb83', 3)
    c.restore()
  }
  plate(c, 'M160 88 L196 55 L238 88 L196 121 Z', brass, '#4a220c', 6)
  plate(c, 'M180 88 L196 70 L216 88 L196 106 Z', band(c, 70, 106, ['#9bffff','#145754','#123938']), '#ffe19c', 5)
  return c.canvas
}

// A bronze horned boss and two ranks of spear points travel as a single
// shield. Reusing the same etching keeps even a full line inexpensive.
export function warShield() {
  const c = paper(280, 340)
  c.lineJoin = 'round'
  const rim = band(c, 124, 330, bronze)
  const steel = band(c, 0, 92, ['#fff3bd','#dec496','#755c42','#b2a785'])
  c.save()
  c.translate(140,230)
  for (const angle of [-0.5,-0.13,0.26,0.56]) {
    c.save()
    c.rotate(angle)
    c.translate(0, (1 + Math.sin(16 * angle)) * 17)
    plate(c, 'M-5 -165 H5 V-22 H-5 Z', '#8d4521')
    plate(c, 'M0 -226 L16 -170 L0 -151 L-16 -170 Z', steel, '#2a1612', 5)
    plate(c, 'M0 -220 L14 -170 L0 -154 Z', '#372425', '', 0)
    plate(c, 'M-9 -159 L9 -159 L15 -130 L-1 -141 L-20 -104 L-9 -142 Z', '#ab3219')
    c.restore()
  }
  c.restore()
  const lacquer = c.createRadialGradient(112,184,16,140,228,95)
  lacquer.addColorStop(0, '#a0421b')
  lacquer.addColorStop(0.78, '#511914')
  lacquer.addColorStop(1, '#160e13')
  for (const [r,fill] of [[105,rim],[89,lacquer]] as const) {
    c.fillStyle = fill
    c.lineWidth = 6
    c.strokeStyle = '#240e0a'
    c.beginPath()
    c.arc(140,228,r,0,2 * Math.PI)
    c.stroke()
    c.fill()
  }
  for (let i = 0; i < 20; i++) {
    const a = Math.PI * .1 * i
    c.beginPath()
    c.arc(140 + Math.cos(a) * 97,228 + Math.sin(a) * 97,4,0,2 * Math.PI)
    c.lineWidth = 2
    c.strokeStyle = '#401f12'
    c.stroke()
    c.fillStyle = '#ffe9a2'
    c.fill()
  }
  for (const side of [-1,1]) {
    c.save()
    c.translate(140,0)
    c.scale(side,1)
    plate(c, 'M9 190 Q82 193 105 116 Q111 209 47 225 L30 268 L-1 283 L-1 177 Z', rim, '#2c120c', 6)
    plate(c, 'M8 240 L13 216 L45 208 L24 239 Z', '#2c1008', '#ffe08d', 3)
    plate(c, 'M9 219 L34 217 L17 228 Z', '#ffca48', '', 0)
    c.restore()
  }
  plate(c, 'M117 255 Q140 245 163 255 L159 274 L140 286 L121 274 Z', '#2d140b', '#fbc465', 5)
  return c.canvas
}

// One half of the ward, drawn twice in opposition. Leave the face visible
// between the two arcs until the instant the spell is intercepted.
export function wardArc() {
  const c = paper(448, 448)
  const glass = band(c, 22, 340, ['#e2ffff','#50d8ff','#114892','#07193c'])
  plate(c, 'M13 238 A211 211 0 0 1 397 105 Q321 34 212 67 Q75 95 26 302 Z', glass, '#efffff', 4)
  plate(c, 'M21 213 Q40 46 194 24 Q72 77 21 213 Z', '#f0ffff', '', 0)
  plate(c, 'M47 292 Q65 118 238 79 Q75 145 47 292 Z', '#90e9ff', '', 0)
  c.translate(224,224)
  c.rotate(-Math.PI * 0.51)
  for (let i = 0; i < 5; i++) {
    c.rotate(0.33)
    for (let j = 0; j < 3; j++) {
      c.fillStyle = '#113559'
      c.fillRect(-16, -202 + j * 9, 32, 5)
      if (i & (1 << j)) {
        c.fillStyle = '#d6ffff'
        c.fillRect(-3, -202 + j * 9, 6, 5)
      }
    }
  }
  return c.canvas
}
