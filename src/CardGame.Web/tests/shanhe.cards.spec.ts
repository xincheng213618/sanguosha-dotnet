import { test, expect } from '@playwright/test'
import type { Available, Setup } from '../src/shanhe/protocol'
import type { PrintedCard } from '../src/art'

test('山河图 · 按篇章公开牌面总数和来源，不公开牌序或战斗信息', async ({ request }) => {
  const setup: Setup = await (await request.get('/api/shanhe/setup')).json()
  const index: PrintedCard[] = await (await request.get('/api/card-index')).json()
  const cards = new Map(index.map(card => [card.kind, card]))
  expect(setup.editions.length).toBeGreaterThan(0)
  for (const { id } of setup.editions) {
    const result: Available = await (await request.get('/api/shanhe/available', {
      params: { edition: id, difficulty: 1 },
    })).json()
    const faces = result.cards!
    expect(faces.every(face => cards.has(face.kind))).toBe(true)
    expect(new Set(faces.map(face => [face.kind, face.suit, face.rank].join('/'))).size).toBe(faces.length)
    expect(new Set(faces.map(face => Object.keys(face).sort().join(','))))
      .toEqual(new Set(['deckCount,kind,rank,reward,shop,suit']))
    const deck = faces.filter(face => face.deckCount > 0)
    expect(deck.reduce((sum, face) => sum + face.deckCount, 0)).toBe(135)
    expect(deck.some(face => cards.get(face.kind)?.slot)).toBe(false)
    expect(faces.some(face => face.kind === 'XingtianAxe')).toBe(false)
    if (id === 'lords-dong-local') {
      expect(faces).toContainEqual(expect.objectContaining({ kind: 'BaguaFormation', reward: false, shop: true }))
    } else if (id.endsWith('-2026')) {
      expect(faces).toContainEqual(expect.objectContaining({ kind: 'Dilu', reward: true, shop: false }))
      expect(faces).toContainEqual({ kind: 'ShanheXingtianAxe', suit: 'Heart', rank: 5, deckCount: 0, reward: true, shop: true })
    }
  }
})

test.use({ hasTouch: true, viewport: { width: 390, height: 844 } })
test('山河图 · 触屏筛选、同名武器、分层返回与全库只读浏览', async ({ page }) => {
  const changes: string[] = []
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/api/shanhe/')) changes.push(r.url()) })
  await page.goto('/#shanhe')
  await page.getByRole('button', { name: '卡牌图鉴', exact: true }).tap()
  const atlas = page.getByRole('dialog', { name: '卡牌图鉴', exact: true })
  const tab = (name: string) => atlas.getByRole('button', { name, exact: true })
  const search = atlas.getByRole('searchbox')
  await tab('集市').tap()
  await search.fill('刑天 红桃5')
  await atlas.getByRole('button', { name: /刑天破军斧/ }).tap()
  const detail = page.getByRole('dialog', { name: /刑天破军斧/ })
  await expect(detail).toContainText('攻击范围 4')
  await expect(detail).toContainText(/红桃 5\s+征程奖励\s+集市/)
  await page.keyboard.press('Escape')
  await expect(detail).toHaveCount(0)
  await search.fill('藤甲')
  await atlas.getByRole('button', { name: /^藤甲/ }).first().tap()
  const study = page.getByRole('dialog', { name: /^藤甲/ })
  await expect(study).toContainText(/山河册 · [未已]研习/)
  await study.getByRole('button', { name: '关闭' }).tap()
  await tab('出征牌堆').tap()
  await expect(atlas).toContainText('没有匹配的牌面')
  await search.press('Escape')
  await expect(search).toHaveValue('')
  await expect(atlas).toContainText('共 135 张')
  await page.setViewportSize({ width: 844, height: 390 })
  await atlas.getByRole('combobox').selectOption({ label: '装备牌' })
  await expect(atlas).toContainText('没有匹配的牌面')
  await tab('征程奖励').tap()
  await expect(atlas.getByRole('button', { name: /刑天破军斧/ })).toHaveCount(1)
  await tab('全库').tap()
  await search.fill('刑天')
  await expect(atlas.getByRole('article')).toHaveCount(2)
  await expect(atlas.getByRole('article').filter({ hasText: '山河图' })).toHaveCount(1)
  await expect(atlas.getByRole('article').filter({ hasText: '神武再世' })).toHaveCount(1)
  await tab('关闭').tap()
  await expect(atlas).toHaveCount(0)
  expect(changes).toEqual([])
})
