import type { Stage } from './stage'
import { randomStream, type Tone } from './textures'
import { clamp } from './timeline'

export const pi = Math.PI
export const mix = (a: number, b: number, t: number) => a + (b - a) * t
export const out = (t: number) => 1 - (1 - clamp(t)) ** 3
export const pulse = (t: number, rise = 0.12, fall = 0.38) => clamp(t / rise) * clamp((1 - t) / fall)

export function particles(stage: Stage, tone: Tone, x: number, y: number, size: number, p: number, seed: number, count = 34) {
  const rand = randomStream(seed * 13579 + 47)
  const spark = stage.brush('spark', tone)
  const flare = stage.brush('star', tone)
  for (let i = 0; i < count; ++i) {
    const t = (p - 0.12 * rand()) / (0.32 + 0.66 * rand())
    const angle = rand() * pi * 2
    const distance = size * (0.35 + rand() * 0.68) * out(t)
    const width = Math.min(size, 186) * (0.035 + rand() * 0.065)
    if (t < 0 || t > 1) continue
    const xx = x + Math.cos(angle) * distance
    const yy = y + Math.sin(angle) * distance * 0.79 + size * (tone === 'jade' ? -0.5 : 0.16) * t * t
    const life = pulse(t, 0.08, 0.54)
    if (i % 7 === 0) stage.draw(flare, xx, yy, width * 2, width * 2, angle + t, life, true)
    else stage.draw(spark, xx, yy, width * (3.6 - t * 3.3), width * 0.37, angle, life, true)
  }
}
