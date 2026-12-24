import { expect, test, type Locator, type Page } from '@playwright/test'
import type { Command, JourneyView } from '../src/shanhe/protocol'

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
const click = (page: Page, name: string) => button(page, name).click()
const state = async (page: Page): Promise<JourneyView> => (await page.request.get('/api/shanhe')).json()

async function command(page: Page, control: Locator, operation: string): Promise<JourneyView> {
  const [response] = await Promise.all([
    page.waitForResponse(r => r.url().endsWith('/api/shanhe/command') &&
      r.request().postDataJSON()?.operation === operation),
    control.click(),
  ])
  expect(response.ok(), operation + ' rejected ' + response.status()).toBeTruthy()
  return response.json()
}

async function prepare(page: Page) {
  await page.goto('/#shanhe')
  await expect(button(page, '新的征程')).toBeVisible({ timeout: 45000 })
  await click(page, '新的征程')
  await expect(page.locator('.sh-recruits button')).toHaveCount(5)
  await expect(page.locator('select[aria-label="难度"] option')).toHaveCount(25)
  await click(page, '五阶 · 重生')
  await click(page, '自选武将')
  await page.getByRole('searchbox').fill('classic:guan-yu')
  await page.locator('.sh-recruits button').first().click()
  await expect(page.locator('.sh-general h2')).toContainText('关羽')
}

test.beforeEach(async ({ page }) => {
  test.setTimeout(90000)
  await page.addInitScript(() => localStorage.setItem('card.profile', JSON.stringify({ name: '行旅', speed: 2, effects: false })))
})

test('山河图 · 原生地图、战斗退出、关卡重试与浏览器身份隔离', async ({ page, browser }) => {
  await prepare(page)
  const initial = await command(page, button(page, '确认出征'), 'start')
  expect(initial.run?.phase).toBe('Map')
  expect(initial.run?.playerRank).toBe(5)
  await expect(page.locator('.sh-site.open')).toHaveCount(2)
  expect(await page.locator('.sh-atlas').evaluate(e => getComputedStyle(e).backgroundImage)).toContain('map5_')
  await click(page, '查看敌情')
  await expect(page.locator('.sh-member').first()).toBeVisible()
  const attempt = await command(page, button(page, '进入战斗'), 'begin')
  expect(attempt.battle?.game?.pendingDecision?.kind).toBe('OpeningHand')
  expect(attempt.battle?.game?.seed).toBeNull()
  expect(attempt.battle?.game?.players.slice(1).every(p => !p.hand.length)).toBe(true)
  await expect(button(page, '确定起手牌')).toBeVisible()
  await command(page, button(page, '重新发牌'), 'input')
  await click(page, '返回地图')
  const retired = await command(page, button(page, '退出当前挑战'), 'retreat')
  expect(retired.battle).toBeNull()
  expect(retired.run?.pending?.attemptNumber).toBe(1)
  await page.reload()
  await expect(button(page, '重新挑战')).toBeVisible()
  const retry = await command(page, button(page, '重新挑战'), 'begin')
  expect(retry.battle?.room.id).not.toEqual(attempt.battle?.room.id)
  expect(retry.run?.gold).toEqual(initial.run?.gold)
  await click(page, '返回地图')
  await command(page, button(page, '保存进度并退出'), 'retreat')
  const stored = await page.request.get('/api/shanhe/export/campaign')
  const save = await stored.json()
  expect(save.Battle).toBeUndefined()
  expect(save.Campaign.Commands.length).toBeGreaterThan(1)
  const other = await browser.newContext()
  try {
    const base = new URL(page.url()).origin + '/api/shanhe'
    const empty = await (await other.request.get(base)).json()
    expect(empty.hasSave).toBe(false)
    expect((await other.request.get(base + '/export/campaign')).status()).toBe(404)
    expect((await other.request.post(base + '/command', {
      data: { operation: 'end', version: retired.version },
      headers: { 'X-Card-Shanhe': '1' },
    })).status()).toBe(409)
  } finally { await other.close() }
  expect((await state(page)).run?.pending?.attemptNumber).toBe(2)
})

test('山河册 · 桌面版进度、研习、方案复制、出征草拟和结算', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/#shanhe')
  await expect(button(page, '存档管理')).toBeVisible({ timeout: 45000 })
  await click(page, '存档管理')
  const file = (data: object) => ({ name: 'shanhe-codex.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(data)) })
  await page.getByLabel('导入山河册').setInputFiles(file({ FormatVersion: 1, Books: 20 }))
  await click(page, '确认导入')
  await expect(page.locator('.sh-open-book')).toContainText('20 图册')
  await page.locator('.sh-open-book').click()
  await expect(page.locator('.sh-tree button')).toHaveCount(150)
  await page.locator('.sh-tree [data-entry="2"]').click()
  await page.getByRole('button', { name: /研习路线 · 6/ }).click()
  const studied = await command(page, button(page, '确认研习'), 'unlock')
  expect(studied.profile.books).toBe(14)
  const equipped = await command(page, button(page, '装备至第 1 位'), 'equip')
  expect(equipped.profile.equippedTacticIds[0]).toBe('codex-2')
  await click(page, '复制方案')
  await page.getByLabel('方案名称').fill('战法副本')
  await command(page, button(page, '确认复制'), 'plan-create')
  const changed = await command(page, button(page, '卸下战法'), 'remove')
  expect(changed.profile.equippedTacticIds[0]).toBeNull()
  const original = changed.profile.loadoutPlans[0]
  expect(original.equippedTacticIds[0]).toBe('codex-2')
  await page.getByLabel('战法方案').selectOption(original.id)
  await expect(button(page, '卸下战法')).toBeEnabled()
  await click(page, '关闭')
  await click(page, '新的征程')
  const began = await command(page, button(page, '确认出征'), 'start')
  expect(began.run?.phase).toBe('OpeningSkillDraft')
  await page.locator('.sh-offer').first().click()
  await click(page, '重新选择')
  expect((await state(page)).version).toEqual(began.version)
  await page.locator('.sh-offer').first().click()
  await command(page, button(page,'确认领取'), 'opening')
  await expect(page.locator('.sh-route')).toBeVisible()
  const progress = await (await page.request.get('/api/shanhe/export/campaign')).json()
  expect(progress.Campaign.Options.EquippedTacticIds).toEqual(['codex-2'])
  await click(page, '结束征程')
  const ended = await command(page, button(page, '确认结束'), 'end')
  expect(ended.run?.phase).toBe('Lost')
  expect(ended.profile.runRecords[0].won).toBe(false)
  expect(ended.profile.books).toBe(14)
  await expect(page.locator('.sh-ending')).toBeVisible()
  await click(page, '存档管理')
  await page.getByLabel('导入征程存档').setInputFiles(file({ FormatVersion: 1, Campaign: null }))
  await click(page, '确认导入')
  await expect(page.getByRole('alert')).toContainText('保留')
  expect((await state(page)).version).toEqual(ended.version)
  await page.getByRole('dialog', { name: '操作未完成' }).getByRole('button', { name: '关闭' }).click()
  await page.getByLabel('导入征程存档').setInputFiles(file(progress))
  await click(page, '确认导入')
  await expect(page.locator('.sh-route')).toBeVisible()
  expect((await state(page)).run?.extraSkills).toHaveLength(1)
})

async function checkMarket(page: Page, stock: NonNullable<JourneyView['run']>['shopItems']) {
  const market = page.getByRole('dialog', { name: /集市$/ })
  const tabs = market.getByRole('navigation', { name: '商品分类' }).getByRole('button')
  await expect(tabs.first()).toHaveText('战法')
  await expect(tabs.first()).toHaveAttribute('aria-pressed','true')
  const names: string[] = []
  for (const tab of await tabs.all()) {
    await tab.click()
    const items = market.locator('.stall-item')
    await expect(items.first()).toBeVisible()
    names.push(...await items.evaluateAll(goods => goods.map(g => g.getAttribute('aria-label')!)))
    await expect(market.locator('.stall-row')).not.toContainText(/限获得一份|不占额外技能槽|占用一个额外技能槽/)
  }
  expect(names.sort()).toEqual(stock.map(i => i.name.replace(/^(战法|传习)\s*·\s*/, '')).sort())
  await tabs.first().click()
}

test('山河图 · 本地篇章、常驻集市和战中集市', async ({ page }) => {
  await prepare(page)
  await click(page, '2026专属形态')
  await expect(page.locator('select[aria-label="难度"] option')).toHaveCount(3)
  const start = await command(page, button(page, '确认出征'), 'start')
  expect(start.run?.hasPersistentMarket).toBe(true)
  const screen = page.viewportSize()!
  await page.setViewportSize({ width: 375, height: 812 })
  await click(page, '行囊')
  await expect(page.getByRole('dialog', { name: '征程行囊' })).toContainText('关羽')
  await click(page, '关闭')
  expect(await page.locator('.sh-hud').evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
  await page.setViewportSize(screen)
  await click(page, '集市')
  await checkMarket(page, start.run!.shopItems)
  const info = page.locator('.sh-product-rule summary').first()
  await info.focus()
  await page.keyboard.press('Enter')
  await expect(page.locator('.sh-product-rule[open]')).toHaveCount(1)
  await click(page, '装备')
  const gear = page.locator('.sh-product').first()
  await expect(gear.locator('summary .card-face .rank')).toBeVisible()
  await gear.locator('summary').click()
  await expect(gear.locator('.sh-slot-info')).toContainText('初始')
  const face = gear.locator('.stall-detail .card-face').first()
  await expect(face).toBeVisible()
  await expect(face.locator('.rank')).toBeVisible()
  await expect.poll(() => face.locator('.card-picture').evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0)
  expect((await state(page)).version).toEqual(start.version)
  await click(page, '关闭')
  await click(page, '查看敌情')
  await command(page, button(page, '进入战斗'), 'begin')
  await expect(button(page, '战中集市')).toBeDisabled()
  await command(page, button(page, '确定起手牌'), 'input')
  await click(page, '战中集市')
  await expect(page.getByRole('dialog', { name: '战中集市' })).toBeVisible()
  await checkMarket(page, start.run!.shopItems)
  await click(page, '关闭')
  await click(page, '返回地图')
  await click(page, '结束征程')
  const result = await command(page, button(page, '确认结束'), 'end')
  expect(result.battle).toBeNull()
  expect(result.run?.phase).toBe('Lost')
  expect(result.run?.gold).toEqual(start.run?.gold)
})

test('行军集市 · 只读查阅、横向翻页、购买与替换各自提交正确的商品', async ({ page }) => {
  await prepare(page)
  await click(page, '2026专属形态')
  const market = await command(page, button(page, '确认出征'), 'start')
  const run = market.run!
  // Fix only the offers and purse. A normal start is random and too poor to buy a tactic.
  const items = run.shopItems
  const first = items[0]
  const gear = items.find(i => i.reward?.startingEquipment?.length)!
  const skill = items.find(i => i.reward?.skillId)!
  const description = '初始手牌-2，摸牌数+3不占额外技能槽，本次征程限获得一份。'
  const name = '战法·招募后勤Ⅲ'
  Object.assign(first, { name, description, goldCost: 500, choiceId: '$shop:0:tactic-build-2161',
    reward: { ...first.reward, id: 'tactic-build-2161', name, description, rarity: 3 } })
  run.gold = 1150
  run.startingEquipment = gear.reward!.startingEquipment!
  run.extraSkillSlots = 1
  run.extraSkills = [{ id: 'old', name: '旧技能', description: '测试替换' }]
  Object.assign(skill, { requiresSkillReplacement: true, replaceableSkillIds: ['old'] })
  for (const item of [first, gear, skill]) Object.assign(item, { canPurchase: true, state: 'Available' })
  const calls: Command[] = []
  await page.route('**/api/shanhe', r => r.fulfill({ json: market }))
  await page.route('**/api/shanhe/command', r => {
    const input: Command = r.request().postDataJSON()
    calls.push(input)
    if (input.id === first.choiceId) Object.assign(first, { canPurchase: false, state: 'Purchased' })
    return r.fulfill({ json: market })
  })
  await page.reload()
  await click(page, '集市')
  const product = page.getByRole('article', { name: '招募后勤Ⅲ' })
  await expect(product.locator('.stall-effect')).toHaveText('初始手牌-2，摸牌数+3。')
  const cover = product.locator('summary')
  await expect(cover).toHaveAttribute('title', '初始手牌-2，摸牌数+3。')
  await cover.press('Space')
  await expect(product.locator('.stall-detail')).toContainText('支付 500 铜币后余 650')
  await cover.press('Enter')
  await expect(product.locator('.stall-detail')).toBeHidden()
  await click(page, '下一批商品')
  await expect(button(page, '上一批商品')).toBeEnabled()
  await click(page, '上一批商品')
  await expect(button(page, '上一批商品')).toBeHidden()
  await expect(product).toBeInViewport({ ratio: 0.98 })
  expect(calls).toEqual([])
  await command(page, product.locator('.sh-purchase'), 'buy')
  await expect(product.getByAltText('已购得')).toBeVisible()
  await expect(product.locator('.sh-purchase')).toBeDisabled()
  await click(page, '搜索商品')
  await page.getByRole('searchbox').fill(gear.name)
  const purchase = page.locator('.stall-item .sh-purchase').first()
  await purchase.click()
  const confirm = page.getByRole('dialog', { name: '替换装备' })
  await expect(confirm).toBeVisible()
  await confirm.getByRole('button', { name: '重新选择' }).click()
  expect(calls).toHaveLength(1)
  await purchase.click()
  await command(page, button(page, '确认购买'), 'buy')
  await click(page, '技能')
  await purchase.click()
  const replace = page.getByRole('dialog', { name: '选择替换技能' })
  await expect(replace).toBeVisible()
  await command(page, replace.getByRole('button', { name: /旧技能/ }), 'buy')
  await command(page, page.locator('.stall-refresh'), 'refresh')
  expect(calls.map(({operation, id, replace}) => [operation, id, replace])).toEqual([
    ['buy', first.choiceId, undefined], ['buy', gear.choiceId, undefined],
    ['buy', skill.choiceId, 'old'], ['refresh', undefined, undefined],
  ])
})

test('山河图 · 2024 篇章的出征准备和旧版本写入保护', async ({ page }) => {
  await prepare(page)
  await click(page, '2024主题本地版')
  await click(page, '战法图鉴')
  const atlas = page.getByRole('dialog', { name: '战法图鉴' })
  await expect(atlas).toContainText('2024主题本地版')
  await atlas.getByRole('searchbox', { name: '搜索战法' }).fill('近身术')
  await expect(atlas.locator('article')).toHaveCount(1)
  await expect(atlas.locator('article')).toContainText('距离')
  await atlas.getByRole('button',{ name: '关闭' }).click()
  const began = await command(page, button(page, '确认出征'), 'start')
  expect(began.run?.hasPersistentMarket).toBe(false)
  const arrived = await command(page, button(page, '前往此地'), 'move')
  expect(arrived.run?.phase).toBe('NodeChoice')
  const choice = await command(page, page.locator('.sh-option:enabled').filter({ hasText: '近身术' }), 'choice')
  expect(choice.run?.phase).toBe('Map')
  expect(choice.run?.tactics[0]?.name).toContain('近身术')
  const stale = await page.request.post('/api/shanhe/command', {
    headers: { 'X-Card-Shanhe': '1' },
    data: { operation: 'end', version: began.version },
  })
  expect(stale.status()).toBe(409)
  expect((await state(page)).version).toBe(choice.version)
  await page.keyboard.press('F5')
  await expect(page.getByRole('status')).toContainText('已保存')
  await expect(button(page, '查看敌情')).toBeVisible()
  await click(page, '查看敌情')
  const attempt = await command(page, button(page, '进入战斗'), 'begin')
  const beforeInspect = attempt.version
  const mark = button(page, '查看战法 近身术')
  await expect(mark.locator('img')).toHaveAttribute('src','/art/Shanhe/2302.png')
  await expect(page.locator('.skill-rail')).not.toContainText('近身术')
  await mark.click()
  const details = page.getByRole('dialog').last()
  await expect(details).toContainText('近身术')
  await expect(details).toContainText('当前战法')
  await details.getByRole('button',{ name: '关闭', exact:true }).click()
  await expect(button(page, '确定起手牌')).toBeVisible()
  expect((await state(page)).version).toEqual(beforeInspect)
})
