import { clamp } from './timeline'

export type Tone = 'gold' | 'fire' | 'thunder' | 'ice' | 'jade' | 'blood'

const colors = {
  gold:    ['#ffa132', '#ffdd86', '#fffceb'],
  fire:    ['#ff2907', '#ff8c15', '#fff3a5'],
  thunder: ['#6741ff', '#a6a0ff', '#f7f3ff'],
  ice:     ['#0984d4', '#55d8ff', '#eaffff'],
  jade:    ['#09af71', '#63f3af', '#eeffe3'],
  blood:   ['#df1d18', '#ff5933', '#ffe1a0'],
}

// Repeatable grain and debris even when the player scrubs backwards.
export function randomStream(seed: number) {
  let x = (seed | 0) || 1
  return () => {
    x ^= x << 13
    x ^= x >>> 17
    x ^= x << 5
    return (x >>> 0) / 4294967296
  }
}

const grain = Float32Array.from({ length: 256 * 256 }, randomStream(572))
function noise(x: number, y: number) {
  const i = Math.floor(x)
  const j = Math.floor(y)
  const u = x - i
  const v = y - j
  const left = i & 255
  const right = (i + 1) & 255
  const top = (j & 255) << 8
  const bottom = ((j + 1) & 255) << 8
  return (1 - v) * ((1 - u) * grain[top + left] + u * grain[top + right])
    + v * ((1 - u) * grain[bottom + left] + u * grain[bottom + right])
}

export function paper(w: number, h: number) {
  const canvas = document.createElement('canvas')
  canvas.width = w
  canvas.height = h
  // These are single-use texture sources, never animation surfaces. Keeping a
  // CPU backing store avoids a GPU readback when Pixi uploads a painted frame.
  return canvas.getContext('2d', { willReadFrequently: true })!
}

function ramp(tone: Tone) {
  const [low, middle, high] = colors[tone].map(color => parseInt(color.slice(1), 16))
  const lut = new Uint8ClampedArray(256 * 4)
  for (let i = 0; i < 256; ++i) {
    const a = i < 140 ? low : middle
    const b = i < 140 ? middle : high
    const t = i < 140 ? i / 140 : (i - 140) / 115
    for (let j = 0; j < 3; ++j) {
      const shift = 16 - j * 8
      lut[4 * i + j] = ((a >> shift) & 255) * (1 - t) + ((b >> shift) & 255) * t
    }
  }
  return (p: Uint8ClampedArray, index: number, heat: number, alpha: number) => {
    const t = 4 * Math.floor(255 * clamp(heat))
    p[index] = lut[t]
    p[index + 1] = lut[t + 1]
    p[index + 2] = lut[t + 2]
    p[index + 3] = 255 * alpha
  }
}

// All six palettes share the same stroke. Cache just its luminance and opacity
// so changing elements never re-runs the noise octaves in the middle of a hit.
let swath: Uint8ClampedArray | undefined
function stroke(tone: Tone | 'ink') {
  const w = 640
  const h = 160
  const c = paper(w, h)
  const pixels = c.createImageData(w, h)
  const data = pixels.data
  const color = ramp(tone === 'ink' ? 'gold' : tone)
  const ink = tone === 'ink'
  if (!ink && swath) {
    for (let i = 0; i < swath.length; i += 2) color(data, i * 2, swath[i] / 255, swath[i + 1] / 255)
    c.putImageData(pixels, 0, 0)
    return c.canvas
  }
  const field = ink ? undefined : new Uint8ClampedArray(w * h * 2)
  for (let i = 0; i < w; ++i) {
    const u = i / w
    const x = u * 2 - 1
    const span = Math.sqrt(1 - x * x)
    const arc = x * x * 0.48 - 0.24
    const warp = (noise(u * 7, 95) - 0.5) * 0.15 + (noise(u * 24, 86) - 0.5) * 0.06
    for (let j = 0; j < h; ++j) {
      const t = (j / h * 2 - 1) - arc
      const y = t - warp
      const band = noise(u * 5, y * 15 + 48) * 0.74 + noise(u * 20, y * 70 + 1) * 0.26
      const fibre = noise(u * 13, y * 78)
      const k = 4 * (j * w + i)
      const fleck = noise(i, j)
      if (!field) {
        const edge = (span * 0.45 + (band - 0.5) * 0.54 + (fibre - 0.5) * 0.21 - Math.abs(y))
        const a = clamp(edge * 12 + (fleck - 0.5) * 1.2) * clamp(span * 3)
        data[k] = 8 + fleck * 5
        data[k + 1] = 17 + fleck * 6
        data[k + 2] = 26 + fleck * 9
        data[k + 3] = 250 * a * (0.55 + 0.55 * band + fibre * 0.2)
      } else {
        const glint = Math.abs(t + 0.145 * span)
        const core = clamp(1 - glint * 10 / (span + 0.001))
        const width = span * (0.42 + 0.58 * u)
        const edge = width * (band * 0.82 - 0.08) - Math.abs(y)
        const fringe = clamp(edge * 14 + fibre * 1.3 - 0.65) * width
        const a = Math.max(core * 1.6, fringe * (0.6 + 0.65 * fibre)) * clamp(span * 3)
        const heat = core * 2 + fringe * 0.68 + (fleck - 0.5) * 0.12
        field[k / 2] = heat * 255
        field[k / 2 + 1] = a * 255
        color(data, k, field[k / 2] / 255, a)
      }
    }
  }
  if (field) swath = field
  c.putImageData(pixels, 0, 0)
  return c.canvas
}

function light(tone: Tone, kind: 'halo' | 'spark' | 'star') {
  const size = kind === 'spark' ? 56 : 200
  const c = paper(size, size)
  c.translate(size * 0.5, size * 0.5)
  const [low, mid, high] = colors[tone]
  const glow = c.createRadialGradient(0, 0, 0, 0, 0, size * 0.5)
  glow.addColorStop(0, kind === 'halo' ? mid : high)
  glow.addColorStop(0.18, mid + 'c8')
  glow.addColorStop(0.42, low + '64')
  glow.addColorStop(0.72, low + '17')
  glow.addColorStop(1, low + '00')
  c.fillStyle = glow
  c.fillRect(-size / 2, -size / 2, size, size)
  if (kind === 'spark') {
    c.scale(0.96, 0.36)
    c.fillStyle = glow
    c.fillRect(-size / 2, -size / 2, size, size)
  }
  if (kind === 'star') {
    const a = size * 0.42
    const b = size * 0.017
    c.fillStyle = high
    for (let i = 0; i < 4; i++) {
      c.beginPath()
      c.moveTo(-a, 0)
      c.quadraticCurveTo(0, b * 0.3, 0, b * 2)
      c.quadraticCurveTo(0, b * 0.3, a, 0)
      c.quadraticCurveTo(0, -b * 0.3, 0, -b * 2)
      c.quadraticCurveTo(0, -b * 0.3, -a, 0)
      c.fill()
      c.rotate(i === 0 ? Math.PI / 2 : Math.PI / 4)
      c.scale(i === 0 ? 0.78 : 0.63, 1)
    }
  }
  return c.canvas
}

function fire(phase: number) {
  const w = 128
  const h = 192
  const c = paper(w, h)
  const image = c.createImageData(w, h)
  const color = ramp('fire')
  for (let j = 0; j < h; ++j) {
    const y = 1 - j / h
    for (let i = 0; i < w; ++i) {
      const x = (2 * i / w) - 1
      const t = y + 10 * phase
      const warp = 0.48 * (noise(4 * x, 6 * t) - 0.5) + 0.21 * (noise(9 * x, 7 * t) - 0.5)
      const up = t - 0.27 * noise((x + warp) * 6, 5 * t)
      const plume = noise(6 * (x + warp), up * 3) * 0.57 + noise(12 * x + warp * 8, up * 7) * 0.3
        + noise(26 * x + warp * 9, up * 11) * 0.13
      const heat = plume - 0.73 * Math.abs(x + 0.56 * warp) - Math.pow(Math.abs(y - 0.25), 1.35) * 0.88 - 0.08
      const edge = clamp(y * 4) * clamp((1 - y) * 4) * clamp((1 - Math.abs(x)) * 6)
      color(image.data, (j * w + i) * 4, heat * 1.18, edge * clamp(heat * 5.6))
    }
  }
  c.putImageData(image, 0, 0)
  return c.canvas
}

function lightning(phase: number) {
  const c = paper(576, 208)
  const rand = randomStream(91207 + phase * 1023)
  const discharge = (x: number, y: number, tx: number, ty: number, width: number) => {
    const bolt = new Path2D()
    bolt.moveTo(x, y)
    const length = Math.hypot(tx - x, ty - y)
    const jumps = Math.ceil(length / 10)
    for (let i = 1; i <= jumps; ++i) {
      const t = i / jumps
      const amplitude = Math.sin(t * Math.PI) * (width > 2 ? 55 : 16)
      const xx = x + (tx - x) * t + (rand() - 0.5) * amplitude * 0.37
      const yy = y + (ty - y) * t + (noise(xx * 0.018, phase * 10) - 0.5) * amplitude + (rand() - 0.5) * amplitude * 0.62
      if (width > 1 && rand() < 0.13 && xx < 475)
        discharge(xx, yy, xx + 24 + 62 * rand(), yy + (rand() - 0.5) * 124, width * 0.4)
      bolt.lineTo(xx, yy)
    }
    const [low, mid, high] = colors.thunder
    for (const [amount, color] of [[12, low + '22'], [5, low + '63'], [2, mid], [1, high]] as const) {
      c.strokeStyle = color
      c.lineWidth = width * amount
      c.stroke(bolt)
    }
  }
  discharge(8, 104, 568, 104, 3)
  return c.canvas
}

// Unroll an irregular brush stroke around the point of contact. The colour
// field includes torn ink filaments outside the narrow incandescent rim.
function pressureWave(tone: Tone) {
  const size = 320
  const c = paper(size, size)
  const image = c.createImageData(size, size)
  const color = ramp(tone)
  for (let i = 0; i < size * size; i++) {
    const x = (i % size) * 2 / size - 1
    const y = Math.floor(i / size) * 2 / size - 1
    const r = Math.sqrt(x * x + y * y)
    if (r > 1 || r < 0.33) continue
    const a = x / r
    const b = y / r
    const stroke = noise(a * 8, b * 8)
    const bristle = noise(a * 30, b * 30)
    const wave = r - 0.71 + 0.044 * (stroke - 0.5)
    const fleck = noise(10 * x, 10 * y)
    const streak = noise(3 * a + r * 54, b * 2 + r * 32)
    const core = clamp(1 - Math.abs(wave) * 45)
    const wake = clamp(1 - Math.abs(wave + 0.035) * 4.6)
    const spray = clamp((streak + bristle + fleck - 1.5) * 1.45) * wake
    const light = (core * 1.1 + spray + 0.26 * wake * wake) * clamp(stroke * 2)
    color(image.data, i * 4, 0.16 + core + spray * 0.71, light)
  }
  c.putImageData(image, 0, 0)
  return c.canvas
}

function fragment() {
  const c = paper(56, 40)
  c.fillStyle = '#080f15'
  c.beginPath()
  c.moveTo(1, 13)
  c.bezierCurveTo(18, 10, 26, 3, 51, 0)
  c.bezierCurveTo(30, 17, 33, 30, 15, 39)
  c.closePath()
  c.fill()
  return c.canvas
}

export type Pigment = 'halo' | 'spark' | 'star' | 'swipe' | 'ink' | 'ember' | 'bolt' | 'shard' | 'wave'

export function pigment(kind: Pigment, tone: Tone, phase: number) {
  switch (kind) {
    case 'swipe': return stroke(tone)
    case 'ink': return stroke('ink')
    case 'bolt': return lightning(phase)
    case 'wave': return pressureWave(tone)
    case 'ember': return fire(phase)
    case 'shard': return fragment()
    default: return light(tone, kind)
  }
}
