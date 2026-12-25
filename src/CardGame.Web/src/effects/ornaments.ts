import type { Stage } from './stage'
import { paper, randomStream } from './textures'

function metal(c: CanvasRenderingContext2D, size: number) {
  const shine = c.createLinearGradient(0, 0, 0, size)
  for (const [at, color] of [[0, '#4a271a'], [0.19, '#ffe1a2'], [0.35, '#faf3da'], [0.44, '#9d876c'],
    [0.57, '#28252d'], [0.74, '#635349'], [0.9, '#d7b582'], [1, '#432213']] as const) shine.addColorStop(at, color)
  return shine
}

export function arrow() {
  const c = paper(358, 64)
  c.lineJoin = 'round'
  c.fillStyle = '#271519'
  c.fillRect(8, 25, 284, 14)
  c.fillStyle = metal(c, 64)
  c.fillRect(8, 28, 284, 8)
  const head = new Path2D('M258 6 L355 32 L258 58 L278 32 Z')
  c.strokeStyle = '#241512'
  c.lineWidth = 5
  c.stroke(head)
  c.fillStyle = metal(c, 64)
  c.fill(head)
  c.fillStyle = '#fff5b0'
  c.fill(new Path2D('M272 32 L287 28 L351 32 L287 35 Z'))
  for (const side of [1, -1]) {
    c.save()
    c.translate(0, 32)
    c.scale(1, side)
    const tail = new Path2D('M4 28 Q30 17 81 22 L123 4 L26 4 Z')
    c.fillStyle = '#59130e'
    c.fill(tail)
    c.clip(tail)
    c.fillStyle = '#cf3923'
    c.fillRect(4, 8, 116, 15)
    c.strokeStyle = '#ed9950'
    c.lineWidth = 2.2
    for (let i = 7; i < 110; i += 8) {
      c.beginPath()
      c.moveTo(i + 28, 4)
      c.lineTo(i, 23)
      c.stroke()
    }
    c.restore()
  }
  for (const x of [18, 27, 105, 114, 228, 237, 246, 255]) {
    c.fillStyle = '#ffdb91'
    c.fillRect(x, 24, 5, 16)
  }
  return c.canvas
}

// Alternate full links and edge-on links. Repainting the near half last
// interlocks them, even as the suspended chain changes its curvature.
export function link(front: boolean) {
  const c = paper(144, 86)
  if (front) {
    c.beginPath()
    c.rect(0, 43, 144, 43)
    c.clip()
  }
  c.beginPath()
  c.roundRect(15, 16, 114, 54, 27)
  c.lineWidth = 30
  c.strokeStyle = '#160f0e'
  c.stroke()
  c.lineWidth = 22
  c.strokeStyle = metal(c, 86)
  c.stroke()
  c.lineWidth = 4
  c.strokeStyle = '#f9db9d'
  c.stroke()
  c.translate(0, 5)
  c.beginPath()
  c.roundRect(15, 16, 114, 54, 27)
  c.strokeStyle = '#190b0d8a'
  c.stroke()
  return c.canvas
}

export function petal() {
  const c = paper(102, 74)
  const flower = new Path2D('M4 38 C33 -5 82 -5 96 21 Q100 28 87 34 Q103 39 95 51 C75 77 34 74 4 38')
  const pink = c.createLinearGradient(0, 45, 87, 24)
  pink.addColorStop(0, '#ae2047')
  pink.addColorStop(0.49, '#ff84a5')
  pink.addColorStop(0.88, '#ffd7dc')
  pink.addColorStop(1, '#fff6dc')
  c.fillStyle = pink
  c.fill(flower)
  c.strokeStyle = '#ffbfc7'
  c.lineWidth = 3
  c.stroke(flower)
  c.fillStyle = '#be1e532d'
  c.fill(new Path2D('M4 38 Q56 68 87 34 Q60 47 4 38'))
  c.strokeStyle = '#fff8f7b0'
  c.lineWidth = 2
  c.stroke(new Path2D('M10 38 Q51 28 80 34'))
  return c.canvas
}

export function banner() {
  const c = paper(188, 296)
  c.fillStyle = '#25110a'
  c.fillRect(81, 31, 12, 265)
  c.fillStyle = '#ffe697'
  c.fillRect(82, 31, 2, 265)
  c.fillStyle = metal(c, 65)
  c.fill(new Path2D('M87 1 L101 37 L88 55 L74 37 Z'))
  const flag = new Path2D('M12 48 Q96 70 175 43 L155 126 L168 116 L142 181 L151 169 L131 249 L121 214 L99 260 L88 212 L65 246 L52 179 L43 190 L39 145 L30 153 Z')
  const fold = c.createLinearGradient(12, 0, 176, 20)
  for (const [at, color] of [[0, '#66160e'], [0.27, '#d23d19'], [0.58, '#78230f'], [0.85, '#a72e11'], [1, '#42170d']] as const)
    fold.addColorStop(at, color)
  c.fillStyle = fold
  c.fill(flag)
  c.clip(flag)
  c.strokeStyle = '#d39c45'
  c.lineWidth = 11
  c.stroke(flag)
  c.strokeStyle = '#34150c'
  c.lineWidth = 3
  c.stroke(flag)
  c.fillStyle = '#ffe09e'
  c.textAlign = 'center'
  c.font = '101px "Ma Shan Zheng", KaiTi, serif'
  c.fillText('蛮', 94, 166)
  return c.canvas
}

export function dust() {
  const c = paper(300, 168)
  const random = randomStream(341)
  for (let i = 0; i < 220; ++i) {
    const x = 60 + random() * 180
    const y = 130 - Math.sin((x - 60) / 180 * Math.PI) * random() * 76
    const radius = 5 + (1 - i / 220) * 40 * random()
    const plume = c.createRadialGradient(x, y, 0, x, y, radius)
    plume.addColorStop(0, i % 2 ? '#f5bf62af' : '#70341c8f')
    plume.addColorStop(0.58, i % 2 ? '#b9773f57' : '#71381f52')
    plume.addColorStop(1, '#833d1200')
    c.fillStyle = plume
    c.fillRect(x - radius, y - radius, radius * 2, radius * 2)
  }
  return c.canvas
}

// Emblems come from the printed illustration of the actual card.
export function emblem(stage: Stage, art: HTMLImageElement, cold: boolean) {
  return stage.texture('emblem/' + art.src, () => {
    const c = paper(368, 320)
    c.filter = cold ? 'contrast(1.24) sepia(0.72) hue-rotate(155deg)' : 'contrast(1.06) sepia(0.96) saturate(1.55)'
    c.drawImage(art, 20, 56, 146, 132, 0, 0, 368, 320)
    c.filter = 'none'
    const mask = c.createRadialGradient(184, 154, 60, 184, 154, 159)
    mask.addColorStop(0, '#000')
    mask.addColorStop(0.61, '#000f')
    mask.addColorStop(1, '#0000')
    c.globalCompositeOperation = 'destination-in'
    c.fillStyle = mask
    c.fillRect(0, 0, 368, 320)
    return c.canvas
  })
}

export function judgeSeal() { return lacquerBack('判') }
export function cardBack(art?: HTMLImageElement) {
  if (!art) return lacquerBack('鹿')
  const c = paper(240, 336)
  c.beginPath()
  c.roundRect(0, 0, 240, 336, 11)
  c.clip()
  c.drawImage(art, 0, 0, 240, 336)
  return c.canvas
}

function lacquerBack(mark: string) {
  const c = paper(186, 260)
  c.beginPath()
  c.roundRect(1, 1, 184, 258, 7)
  c.clip()
  const lacquer = c.createRadialGradient(91, 127, 25, 91, 127, 151)
  lacquer.addColorStop(0, '#9f3021')
  lacquer.addColorStop(0.66, '#5d221b')
  lacquer.addColorStop(1, '#130e10')
  c.fillStyle = lacquer
  c.fillRect(0, 0, 186, 260)
  const random = randomStream(901)
  for (let i = 0; i < 3400; i++) {
    c.fillStyle = i % 2 ? '#ffd48729' : '#1c172320'
    c.fillRect(186 * random(), 260 * random(), 0.5 + random(), 2)
  }
  c.strokeStyle = metal(c, 260)
  c.lineWidth = 4
  c.strokeRect(6, 6, 174, 248)
  c.lineWidth = 1
  c.strokeRect(12, 12, 162, 236)
  if (mark === '鹿') {
    c.save()
    c.translate(93,130)
    c.beginPath()
    c.arc(0,0,66,0,Math.PI*2)
    c.stroke()
    for (let i = 0; i < 24; i++) {
      c.rotate(Math.PI / 12)
      c.beginPath()
      c.moveTo(-7,67)
      c.lineTo(0,74)
      c.lineTo(7,67)
      c.stroke()
    }
    c.restore()
  }
  c.fillStyle = '#ffe5a7'
  c.textAlign = 'center'
  c.font = (mark === '判' ? 118 : 101) + 'px "Ma Shan Zheng", KaiTi, serif'
  c.shadowColor = '#2a0407'
  c.shadowBlur = 8
  c.fillText(mark, 93, 167)
  return c.canvas
}
