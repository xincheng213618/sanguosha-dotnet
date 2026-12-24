import { expect, test, type Page } from '@playwright/test'
import type { Command, Encounter, JourneyView } from '../src/shanhe/protocol'

const current = async (page: Page): Promise<JourneyView> => (await page.request.get('/api/shanhe')).json()
async function act(page: Page, version: string, input: Command): Promise<JourneyView> {
  const response = await page.request.post('/api/shanhe/command', {
    headers: { 'X-Card-Shanhe': '1' }, data: { ...input, version },
  })
  expect(response.ok()).toBeTruthy()
  return response.json()
}

async function openRoute(page: Page) {
  const run = await act(page, (await current(page)).version, {
    operation: 'start', id: 'classic:guan-yu', edition: 'lords-dong-source-2026', difficulty: 1, rank: 5,
  })
  const node = run.run!.nodes.find(n => n.available && n.kind.endsWith('Battle'))!
  const query = new URLSearchParams({ node: node.id, version: run.version })
  const preview: Encounter = await (await page.request.get('/api/shanhe/preview?' + query)).json()
  return { version: run.version, node, preview }
}

test('山河图 · 战前侦察和入关后恢复使用同一阵容、先手和基础奖励', async ({ page }) => {
  const { version, node, preview } = await openRoute(page)
  const army = preview.formation
  expect(army.initiative).toBe('玩家')
  expect(army.enemies.length).toBeGreaterThan(0)
  expect(army.enemies.every(member => typeof member.openingHandSize === 'number')).toBe(true)
  expect(JSON.stringify(army)).not.toMatch(/"(runSeed|battleSeed|rewardIds|candidateIds|startingDeck)"/i)
  expect((await current(page)).version).toBe(version)
  const arrived = await act(page, version, { operation: 'move', id: node.id })
  const waiting = arrived.run!.pending!
  expect(waiting).toMatchObject({
    enemies: army.enemies, allies: army.allies, transition: army.transition,
    verifiedRoles: army.verifiedRoles, initiative: army.initiative,
    encounterName: preview.name, victoryGold: preview.victoryGold,
    rewardHints: preview.rewardHints, healAfterVictory: preview.healAfterVictory,
  })
  await page.goto('/#shanhe')
  await expect(page.getByRole('heading', { name: preview.name, exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: '进入战斗' })).toBeVisible()
  expect((await current(page)).version).toBe(arrived.version)
})

test('山河图 · 主帅可在第二席，同名前锋、二阶段及待确认阵容都能只读查阅', async ({ page }) => {
  const { version, preview } = await openRoute(page)
  const army = preview.formation
  // Keep the real route and art, fix only the lineup to exercise the different
  // presentation rules without relying on which encounter this profile rolled.
  const base = army.enemies[0]
  const guard = { ...base, boss: false, general: { ...base.general, name: '卫兵' } }
  const chief = { ...base, boss: true, general: { ...base.general, name: '董卓' },
    maxHpBonus: 15 - base.general.baseHp, hp: 12, initialArmor: 4,
    startingHand: ['杀', '闪'], startingCards: ['兵粮寸断'], openingHandSize: 2 }
  army.verifiedRoles = true
  army.enemies = [guard, chief, guard]
  army.transition = {
    general: { ...chief.general, name: '第二形态' }, enemyIndex: 1, hp: 10, maxHp: 15,
    drawCards: 3, equipment: ['无双方天戟'],
  }
  const commands: unknown[] = []
  await page.route('**/api/shanhe/preview?*', route => route.fulfill({ json: preview }))
  page.on('request', request => {
    if (request.url().endsWith('/api/shanhe/command')) commands.push(request.postDataJSON())
  })
  await page.goto('/#shanhe')
  const site = page.locator('.sh-site.open').first()
  await site.click()
  const commander = page.getByRole('button', { name: '2号敌席 · 主帅董卓', exact: true })
  await expect(commander).toBeVisible()
  const armor = await commander.locator('.recon-armor').boundingBox()
  const life = await commander.getByRole('img', { name: '体力 12/15' }).boundingBox()
  expect(life!.y).toBeGreaterThanOrEqual(armor!.y + armor!.height)
  await commander.hover()
  await expect(page.getByRole('tooltip')).toContainText('额外起手牌　兵粮寸断')
  await expect(page.getByRole('group', { name: '前锋阵容' }).getByRole('button')).toHaveCount(2)
  const right = page.getByRole('button', { name: '3号敌席 · 前锋卫兵' })
  await right.press('Enter')
  const info = page.getByRole('dialog', { name: '3号敌席 · 前锋卫兵' })
  await expect(info).toContainText('3号敌席')
  await page.keyboard.press('Escape')
  await expect(info).toBeHidden()
  await page.getByRole('button', { name: '二阶段 · 第二形态' }).click()
  const next = page.getByRole('dialog', { name: '二阶段 · 第二形态' })
  await expect(next).toContainText('10/15')
  await expect(next).toContainText('董卓体力耗尽后原位换将')
  await expect(next).toContainText('无双方天戟')
  await page.keyboard.press('Escape')
  await page.getByRole('button', { name: '关闭', exact: true }).click()
  army.verifiedRoles = false
  army.enemies = [guard, guard, guard]
  army.transition = null
  await page.setViewportSize({ width: 375, height: 812 })
  await site.click()
  await expect(page.getByRole('button', { name: /^\d号敌席 · 卫兵$/ })).toHaveCount(3)
  await expect(page.getByRole('img', { name: /主帅|前锋/ })).toHaveCount(0)
  await page.getByRole('button', { name: '3号敌席 · 卫兵', exact: true }).focus()
  await expect(page.getByRole('button', { name: '3号敌席 · 卫兵', exact: true })).toBeInViewport({ ratio: .95 })
  await expect(page.getByRole('button', { name: '进入战斗' })).toBeInViewport()
  expect(commands).toEqual([])
  expect((await current(page)).version).toBe(version)
})
