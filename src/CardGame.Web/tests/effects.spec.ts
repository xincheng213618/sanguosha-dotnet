import { expect, test, type Locator, type Page } from '@playwright/test'

async function training(page: Page) {
  const errors: Error[] = []
  page.on('pageerror', error => errors.push(error))
  await page.goto('/')
  await page.getByRole('button', { name: '演武场', exact: true }).click()
  const arena = page.locator('.practice')
  const canvas = arena.locator('.fx-host canvas')
  const fighter = (id: number) => arena.locator(`.fighter[data-fx-seat="${id}"]`)
  const action = (name: string) => arena.getByRole('button', { name, exact: true }).click()
  const progress = arena.getByRole('slider', { name: '演出进度' })
  const sample = async (n: number) => {
    // React ignores an input event when playback just reached this same value.
    await progress.fill('0')
    await progress.fill(String(n))
    await expect(progress).toHaveValue(String(n))
  }
  await expect(canvas).toHaveAttribute('data-fx-renderer', /^(webgl|canvas)$/)
  await expect(fighter(4)).toBeVisible()
  return { errors, arena, canvas, fighter, action, sample }
}

// Read only the transparent canvas. DOM portraits, browser text rasterization
// and background changes cannot accidentally satisfy the coverage checks.
async function pixels(canvas: Locator) {
  return canvas.evaluate((element: HTMLCanvasElement) => {
    const context = element.getContext('2d')!
    const { width, height } = element
    const rgba = context.getImageData(0, 0, width, height).data
    let red = 0, blue = 0, visible = 0, opaque = 0, x = 0, y = 0, left = width, right = 0
    for (let i = 0; i < rgba.length; i += 4) {
      if (rgba[i + 3] < 32) continue
      visible++
      if (rgba[i + 3] > 245) opaque++
      const column = (i / 4) % width
      x += column
      if (column < left) left = column
      if (column > right) right = column
      y += Math.floor(i / 4 / width)
      if (rgba[i] > rgba[i + 2] + 32) red++
      if (rgba[i + 2] > rgba[i] + 32) blue++
    }
    return { red, blue, visible, opaque, spread: (right - left) / width, x: x / visible / width, y: y / visible / height }
  })
}

test('演武场飞牌、命中和回放在同一时间轴上，闪避不会掉血', async ({ page }) => {
  const { errors, arena, canvas, fighter, action, sample } = await training(page)
  const target = fighter(4)
  await sample(10)
  const before = Number(await target.getAttribute('data-hp'))
  expect(before).toBeGreaterThan(0)
  await sample(34)
  await expect(target).toHaveAttribute('data-hp', String(before))
  await sample(55)
  await expect(target).toHaveAttribute('data-hp', String(before - 1))
  await sample(10)
  await expect(target).toHaveAttribute('data-hp', String(before))
  await action('闪')
  await sample(60)
  const portrait = target.locator('[data-fx-portrait]')
  await expect.poll(() => portrait.evaluate(el => el.style.translate)).not.toBe('')
  await sample(100)
  await expect(target).toHaveAttribute('data-hp', String(before))
  await expect.poll(() => portrait.evaluate(el => el.style.translate)).toBe('')
  await action('雷杀')
  await arena.getByLabel('预览速度').selectOption('0.25')
  await arena.getByRole('button', { name: '重播' }).click()
  const slider = arena.getByRole('slider', { name: '演出进度' })
  await expect.poll(async () => Number(await slider.inputValue())).toBeGreaterThan(5)
  await arena.getByRole('button', { name: '暂停' }).click()
  const frame = await slider.inputValue()
  await arena.getByLabel('预览速度').selectOption('2')
  await expect(slider).toHaveValue(frame)
  await arena.getByRole('button', { name: '播放' }).click()
  await expect(target).toHaveAttribute('data-hp', String(before - 1))
  await expect(slider).toHaveValue('100')
  await expect(canvas).toHaveCount(1)
  expect(errors).toEqual([])
})

async function withoutWebGL(page: Page) {
  await page.addInitScript(() => {
    const original = HTMLCanvasElement.prototype.getContext
    HTMLCanvasElement.prototype.getContext = new Proxy(original, {
      apply(target, owner, args) {
        return /webgl/.test(args[0]) ? null : Reflect.apply(target, owner, args)
      },
    })
  })
}

test('短音效默认不下载，开启后出牌和命中各播一次，拖动时间条保持静音', async ({ page }) => {
  const downloaded: string[] = []
  page.on('response', response => {
    if (response.url().endsWith('.wav') && response.ok()) downloaded.push(response.url())
  })
  await page.addInitScript(() => {
    const start = AudioBufferSourceNode.prototype.start
    AudioBufferSourceNode.prototype.start = function (...args) {
      if (this.buffer) window.dispatchEvent(new CustomEvent('sample', { detail: this.buffer.duration }))
      start.apply(this, args)
    }
    window.addEventListener('sample', event => {
      const root = document.documentElement
      root.dataset.samples = (root.dataset.samples || '') + ',' + (event as CustomEvent<number>).detail.toFixed(2)
    })
  })
  const { errors, arena, action, sample } = await training(page)
  await sample(100)
  expect(downloaded).toEqual([])
  await action('大厅')
  await page.getByRole('button', { name: '设置', exact: true }).click()
  const sound = page.getByRole('switch', {name: '战斗音效'})
  await expect(sound).not.toBeChecked()
  await sound.click()
  await page.getByRole('button', {name:'完成', exact:true}).click()
  await page.getByRole('button', {name:'演武场', exact:true}).click()
  await expect.poll(() => downloaded.length).toBe(11)
  await expect(arena.getByLabel('演出进度')).toHaveValue('100')
  await page.evaluate(() => { document.documentElement.dataset.samples = '' })
  await action('火杀')
  await expect(page.locator('html')).toHaveAttribute('data-samples', ',0.23,0.50')
  await sample(12)
  await sample(95)
  await expect(page.locator('html')).toHaveAttribute('data-samples', ',0.23,0.50')
  expect(errors).toEqual([])
})

test('无 WebGL 时仍有火雷、切入和方向正确的可复现演出', async ({ page }) => {
  await withoutWebGL(page)
  const { errors, arena, canvas, fighter, action, sample } = await training(page)
  await expect(canvas).toHaveAttribute('data-fx-renderer', 'canvas')
  await sample(31)
  const fire = await pixels(canvas)
  expect(fire.visible).toBeGreaterThan(500)
  expect(fire.red).toBeGreaterThan(fire.blue)
  await sample(78)
  await sample(31)
  expect(await pixels(canvas)).toEqual(fire)
  await action('雷杀')
  await sample(31)
  const thunder = await pixels(canvas)
  expect(thunder.blue).toBeGreaterThan(thunder.red)
  await arena.getByLabel('出手武将').selectOption('2')
  await arena.getByLabel('目标武将').selectOption('0')
  // A lightning strike spans the whole viewport. Use a localized blade hit
  // to compare the effect centroid with the actual recipient.
  await action('普通杀')
  await sample(53)
  const reversed = await pixels(canvas)
  const seat = await fighter(0).boundingBox()
  const host = await canvas.boundingBox()
  expect(Math.abs(reversed.x - (seat!.x + seat!.width / 2 - host!.x) / host!.width)).toBeLessThan(0.15)
  expect(Math.abs(reversed.y - (seat!.y + seat!.height / 2 - host!.y) / host!.height)).toBeLessThan(0.15)
  await page.setViewportSize({ width: 960, height: 600 })
  for (const effect of ['出牌', '闪', '桃', '技能', '阵亡']) {
    await action(effect)
    await sample(effect === '出牌' ? 16 : effect === '阵亡' || effect === '闪' ? 65 : 50)
    expect((await pixels(canvas)).visible, effect).toBeGreaterThan(200)
  }
  expect(errors).toEqual([])
})

test('设备丢失后保留当前帧，重新进入演武场只保留一张画布', async ({ page }) => {
  const { errors, arena, canvas, fighter, sample } = await training(page)
  await sample(31)
  const hp = await fighter(4).getAttribute('data-hp')
  const lost = await canvas.evaluate((el: HTMLCanvasElement) => {
    const gl = el.getContext('webgl2') ?? el.getContext('webgl')
    const extension = gl?.getExtension('WEBGL_lose_context')
    extension?.loseContext()
    return !!extension
  })
  if (lost) {
    await expect(canvas).toHaveAttribute('data-fx-renderer', 'canvas')
    await expect.poll(async () => (await pixels(canvas)).visible).toBeGreaterThan(500)
    await expect(fighter(4)).toHaveAttribute('data-hp', hp!)
    await sample(55)
    await expect(fighter(4)).toHaveAttribute('data-hp', String(Number(hp) - 1))
  }
  await arena.getByRole('button', { name: '大厅', exact: true }).click()
  await expect(canvas).toHaveCount(0)
  await page.getByRole('button', { name: '演武场', exact: true }).click()
  await expect(canvas).toHaveCount(1)
  expect(errors).toEqual([])
})

test('大屏特效图层限制像素数，画面仍覆盖整桌', async ({ page }) => {
  await page.setViewportSize({ width:3840, height:2160 })
  const { canvas, sample, errors } = await training(page)
  await sample(31)
  const surface = await canvas.evaluate((el: HTMLCanvasElement) => ({
    width:el.clientWidth, height:el.clientHeight, pixels:el.width * el.height,
    renderer:el.dataset.fxRenderer,
  }))
  expect(surface.width).toBeGreaterThan(3000)
  expect(surface.height).toBeGreaterThan(1800)
  expect(surface.pixels).toBeGreaterThan(1_000_000)
  expect(surface.pixels).toBeLessThan(surface.renderer === 'webgl' ? 2_310_000 : 1_610_000)
  expect(errors).toEqual([])
})

test('演武场重播五谷、顺手和过拆，选牌与目标牌移动随进度复原', async ({page}) => {
  await withoutWebGL(page)
  const { errors, arena, canvas, action, sample } = await training(page)
  await action('锦囊与判定')
  await action('五谷丰登')
  await sample(52)
  const rack = arena.getByRole('region',{name:'五谷丰登选牌区'})
  await expect(rack.locator('[data-harvest-card]')).toHaveCount(8)
  await expect(rack.locator('[data-harvest-owner]')).toHaveCount(4)
  await expect(rack.locator('button:enabled')).toHaveCount(0)
  await sample(100)
  await expect(rack).toHaveCount(0)
  await sample(10)
  await expect(rack.locator('[data-harvest-owner]')).toHaveCount(0)
  for (const [name,id] of [['顺手牵羊',16],['过河拆桥',17]] as const) {
    await action(name)
    const field = arena.locator('[data-fx-seat="4"] [data-fx-card-id="' + id + '"]')
    await sample(56)
    await expect(field).toHaveCount(1)
    await expect(arena.locator('[data-fx-center] .card-picture')).toHaveAttribute('alt',name)
    expect((await pixels(canvas)).opaque,name).toBeGreaterThan(500)
    await sample(96)
    await expect(field).toHaveCount(0)
    await sample(20)
    await expect(field).toHaveCount(1)
  }
  expect(errors).toEqual([])
})

test('多目标锦囊有各自的表现，宣告和翻判定牌不自行结算体力', async ({ page }) => {
  await withoutWebGL(page)
  const { errors, arena, canvas, action, sample } = await training(page)
  const health = () => arena.locator('.fighter').evaluateAll(nodes => nodes.map(n => n.getAttribute('data-hp')))
  const center = arena.locator('[data-fx-center]')
  await action('锦囊与判定')
  const before = await health()
  expect(before).toHaveLength(8)
  for (const name of ['万箭齐发', '铁索连环', '火攻', '无懈可击', '桃园结义', '南蛮入侵']) {
    await action(name)
    await sample(60)
    const frame = await pixels(canvas)
    expect(frame.visible, name).toBeGreaterThan(1000)
    if (['万箭齐发', '桃园结义', '南蛮入侵'].includes(name)) expect(frame.spread, name).toBeGreaterThan(0.55)
    if (name === '铁索连环') expect(frame.y).toBeLessThan(0.35)
    if (name === '火攻') expect(frame.red).toBeGreaterThan(frame.blue)
    if (name === '无懈可击') expect(frame.blue).toBeGreaterThan(frame.red)
    await expect(center.locator('.card-picture')).toHaveAttribute('alt', name)
    expect(await health(), name).toEqual(before)
  }
  await action('判定')
  await sample(18)
  const back = await pixels(canvas)
  await expect(center.locator('.card-picture')).toHaveCount(0)
  await sample(29)
  // Exclude the translucent halo that remains visible when the card is edge-on.
  expect((await pixels(canvas)).opaque).toBeLessThan(back.opaque * 0.2)
  await sample(56)
  await expect(center.locator('.rank img').first()).toHaveAttribute('src', /rank-black_7\.png$/)
  await expect(center.locator('.rank img').last()).toHaveAttribute('src', /suit-spade\.png$/)
  await sample(100)
  expect((await pixels(canvas)).visible).toBe(0)
  expect(await health()).toEqual(before)
  expect(errors).toEqual([])
})
