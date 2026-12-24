import { expect, test, type Page } from '@playwright/test'
import type { Available, JourneyView, Reward } from '../src/shanhe/protocol'

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
const current = async (page: Page): Promise<JourneyView> => (await page.request.get('/api/shanhe')).json()

async function start(page: Page): Promise<JourneyView> {
  const { version } = await current(page)
  const response = await page.request.post('/api/shanhe/command', {
    headers: { 'X-Card-Shanhe': '1' },
    data: { operation: 'start', id: 'sp:zhao-yun', edition: 'lords-dong-source-2026', difficulty: 1, rank: 5, version },
  })
  expect(response.ok()).toBe(true)
  return response.json()
}

test('山河图 · 自带技能、将阶特质和空槽均与出征资料一致，查看不推进征程', async ({ page }) => {
  const { run, version } = await start(page)
  await page.goto('/#shanhe')
  const skills = page.locator('.exp-skills')
  await expect(skills.getByRole('button')).toHaveText(['龙胆', '冲阵', '重生'])
  await expect(skills.locator('.empty')).toHaveCount(run!.extraSkillSlots)
  await expect(skills.locator('.locked')).toHaveCount(run!.lockedSkillSlots ?? 0)
  await expect(page.locator('.exp-mates, .exp-tactics, .exp-cards')).toHaveCount(0)

  const tip = page.getByRole('tooltip')
  await button(page, '龙胆').focus()
  await expect(tip).toContainText('自带技能')
  await page.keyboard.press('Escape')
  await expect(tip).toHaveCount(0)
  await page.keyboard.press('Space')
  await expect(tip).toContainText('龙胆')
  await button(page, '重生').focus()
  await expect(tip).toContainText('五阶特质')
  await page.keyboard.press('Tab')
  await expect(button(page, '查看队伍')).toBeFocused()
  await button(page, '查看武将特质').click()
  const traits = page.getByRole('dialog', { name: '武将特质与构筑' })
  await expect(traits).toContainText('SP赵云')
  await expect(traits).toContainText('龙胆、冲阵')
  await page.keyboard.press('Escape')
  await expect(traits).toBeHidden()
  expect((await current(page)).version).toBe(version)
})

test('山河图 · 多列行装与队友可翻阅，重复战法和随身装备按实际来源展示', async ({ page }) => {
  const state = await start(page)
  const run = state.run!
  const available: Available = await (await page.request.get(
    '/api/shanhe/available?edition=' + run.edition + '&difficulty=' + run.difficulty)).json()
  const item = available.tactics[0]
  const tactic: Reward = { ...item, skillId: null, tacticSkillId: null, addSkillSlots: 0,
    startingCards: null, startingEquipment: null, gold: 0, heal: 0 }
  // Hold the roster and repeatable rewards fixed to exercise overflow on a fresh profile.
  run.tactics = Array(16).fill(tactic)
  run.startingEquipment = [{ kind: 'QinglongCrescentBlade', suit: 'Spade', rank: 5 }]
  run.startingCards = Array(12).fill({ kind: 'Slash', suit: 'Diamond', rank: 1 })
  run.extraSkillSlots = 4
  run.lockedSkillSlots = 1
  run.extraSkills = [{ id: 'classic:qianxi', name: '潜袭', description: '测试额外技能' }]
  run.companions = Array.from({ length: 4 }, (_, i) => ({ id: 'classic:guan-yu', name: '同行' + i, baseHp: 4,
    source: '奇遇队友 · 精英', story: '招募说明'.repeat(240),
    skills: [{ id: 'classic:wusheng', name: '武圣', description: '测试队友技能' }] }))
  await page.route('**/api/shanhe', route => route.fulfill({ json: state }))
  await page.goto('/#shanhe')
  await expect(page.locator('.exp-tactic')).toHaveCount(18)
  await expect(page.locator('.exp-tactics button')).toHaveCount(16)
  await expect(page.locator('.exp-card .rank')).toHaveCount(12)
  const note = page.getByRole('tooltip')
  await button(page, '潜袭').focus()
  await expect(note).toContainText('已学技能')
  await button(page, '青龙偃月刀 ♠5').focus()
  await expect(note).toContainText('初始装备')
  await button(page, '同行0').focus()
  await expect(note.locator('.exp-companion-art .exp-portrait')).toBeVisible()
  await expect(note).toContainText('奇遇队友 · 精英')
  await expect(note).toContainText('测试队友技能')
  await page.keyboard.press('End')
  await expect.poll(() => note.evaluate(el => el.scrollTop)).toBeGreaterThan(0)
  await page.keyboard.press('Home')
  await expect.poll(() => note.evaluate(el => el.scrollTop)).toBe(0)
  await page.keyboard.press('Escape')
  for (const selector of ['.exp-cards', '.exp-tactics', '.exp-skills', '.exp-mates']) {
    const row = page.locator(selector)
    await row.locator('button').first().hover()
    await page.mouse.wheel(0, 130)
    await expect.poll(() => row.evaluate(el => Math.abs(el.scrollLeft))).toBeGreaterThan(0)
  }
  await page.setViewportSize({ width: 375, height: 812 })
  const hud = page.locator('.sh-expedition-hud')
  expect(await hud.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
  const hand = (await hud.locator('.exp-cards').boundingBox())!
  const tactics = (await hud.locator('.exp-tactics').boundingBox())!
  expect(hand.y).toBeGreaterThanOrEqual((await hud.boundingBox())!.y)
  expect(hand.y + hand.height).toBeLessThanOrEqual(tactics.y)
  await button(page, '行囊').click()
  const pack = page.getByRole('dialog', { name: '征程行囊' })
  await expect(pack).toContainText('青龙偃月刀')
  await button(page, '战法图鉴').click()
  await button(page, '本次已获得').click()
  await expect(pack.getByRole('article')).toHaveCount(1)
  await expect(pack.getByRole('article')).toContainText('已获得 ×16')
  await button(page, '关闭').click()
  expect((await current(page)).version).toEqual(state.version)
})
