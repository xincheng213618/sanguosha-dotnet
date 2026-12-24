import { expect, test, type Page } from '@playwright/test'
import { room } from './fixtures'
import type { RoomView } from '../src/game/protocol'

function finished() {
  const view = room([])
  const ids = [2008,2132,2227,2167,2122,2164,2133,2103,2076,2150,2307,2196]
  view.wushuangTactics = ids.map((id,i) => ({
    id, quality:i % 4 + 1, name:i === 11 ? '招募后勤Ⅲ' : '战法' + i, description:'公开战法详情' + i,
  }))
  Object.assign(view.room,{id:'981763',modeId:'wushuang:solo',modeName:'单骑无双',phase:'Completed',capacity:2,ai:1})
  const game = view.game!
  game.status = 'Completed'
  game.pendingDecision = null
  game.tableOrder = [1,0]
  game.winner = 'TeamB'
  game.winnerTeamId = 'team:red'
  game.wushuang = {
    seat:0, level:1, experience:0, experienceToNextLevel:2, tokens:0, extraSkillIds:[], tacticIds:ids,
    offers:[], purchasedOffers:[], canShop:false, rerollCost:1, levelUpCost:1, remainingMilliseconds:0,
    revision:2, firstNormalSeat:1, extraSkillCapacity:2, freeRerolls:0, replaceableOriginalSkillIds:[],
    phase:'Closed', windowId:1, isLocked:false,
  }
  Object.assign(game.players[0],{generalName:'秦宓',role:'TeamB',teamId:'team:red',wushuangTacticIds:ids,skills:[
    {id:'p1',name:'专对',description:'公开技能详情'},
    {id:'wushuang:tactic-2008',name:'战法0',description:'战法不重复作为技能'},
  ]})
  Object.assign(game.players[1],{generalName:'赵云',role:'TeamA',teamId:'team:blue',isAlive:false,
    wushuangTacticIds:ids.slice(1,11),skills:[{id:'p2',name:'龙胆',description:'对手技能'}]})
  view.summary = {
    formatVersion:1, id:'seat-result', mode:view.room.modeName, recordedAtUtc:'2026-12-12T00:00:00Z', outcome:'Win',
    summary:{turnCount:9, players:game.players.map(p => ({
      seat:p.seat, generalName:p.generalName, camp:p.teamId!, isAlive:p.isAlive, isHuman:p.seat === 0,
      cardsUsed:6, responses:3, damageDealt:p.seat === 0 ? 5 : 2, damageTaken:p.seat === 0 ? 2 : 5,
      recovery:2, rescueCards:1, defeats:0,
    }))},
  }
  return view
}

async function open(page:Page,view:RoomView) {
  await page.emulateMedia({reducedMotion:'reduce'})
  await page.addInitScript(roomId => sessionStorage.setItem('card.seat',JSON.stringify({
    roomId, seat:0, token:'b'.repeat(64),
  })), view.room.id)
  await page.route('**/api/rooms/' + view.room.id, r => r.fulfill({json:view}))
  await page.routeWebSocket('**/stream', ws => ws.onMessage(() => ws.send(JSON.stringify(view))))
  await page.goto('/')
  const result = page.getByRole('dialog',{name:'战局已定'})
  await expect(result).toBeVisible()
  return result
}

test('单骑结算按座位匹配战绩，红方取胜，战法可展开查看并在窄屏收纳',async ({page}) => {
  const result = await open(page,finished())
  await expect(result.locator('.outcome')).toHaveText('己方获胜')
  await expect(result.getByRole('article').first()).toContainText('赵云')
  const mine = result.getByRole('article',{name:'秦宓的战绩'})
  const foe = result.getByRole('article',{name:'赵云的战绩'})
  await expect(mine.locator('dd')).toHaveText(['6','3','5','2','2','1','0'])
  await expect(foe.locator('dd')).toHaveText(['6','3','2','5','2','1','0'])
  await expect(mine.getByRole('group',{name:'武将技能'})).toHaveText('专对')
  await mine.getByRole('button',{name:'专对'}).click()
  await expect(mine.getByRole('status')).toContainText('公开技能详情')
  await expect(mine.locator('[data-tactic]')).toHaveCount(8)
  await mine.getByRole('button',{name:'全部 12 项战法'}).click()
  await expect(mine.locator('[data-tactic]')).toHaveCount(12)
  await expect(foe.locator('[data-tactic]')).toHaveCount(8)
  await expect(mine.locator('[data-tactic="2196"] img')).toHaveAttribute('src','/art/Shanhe/2196.png')
  await mine.getByRole('button',{name:'招募后勤Ⅲ'}).click()
  await expect(mine.getByRole('status')).toContainText('公开战法详情11')
  await foe.getByRole('button',{name:'全部 10 项战法'}).click()
  for (const [width,height] of [[1440,900],[812,375],[480,320],[390,844],[320,568]]) {
    await page.setViewportSize({width,height})
    await expect.poll(() => result.evaluate(dialog => {
      const bounds = dialog.getBoundingClientRect()
      const row = dialog.querySelector('.ws-result-scroll')!
      const foot = dialog.querySelector('footer')!.getBoundingClientRect()
      return row.scrollWidth <= row.clientWidth && dialog.scrollWidth <= dialog.clientWidth &&
        foot.bottom <= bounds.bottom && foot.bottom <= innerHeight &&
        row.getBoundingClientRect().bottom <= foot.top + 1 &&
        [...dialog.querySelectorAll('[data-tactic]')].every(button => {
          const area = button.closest('article')!.getBoundingClientRect()
          const rect = button.getBoundingClientRect()
          return rect.x >= area.x && rect.right <= area.right && rect.top >= area.top && rect.bottom <= area.bottom
        })
    })).toBe(true)
  }
  await mine.getByRole('button',{name:'收起战法'}).click()
  await expect(mine.getByRole('status')).toHaveCount(0)
  await expect(foe.locator('[data-tactic]')).toHaveCount(10)
  await result.getByRole('button',{name:'查看战报'}).click()
  await page.getByRole('button',{name:'关闭战报'}).click()
  await page.getByRole('button',{name:'查看战果'}).click()
  await expect(result).toBeVisible()
})

test('单骑无历史摘要也能显示负局，查看战绩、关窗重看和返回大厅均可操作',async ({page}) => {
  const view = finished()
  view.game!.winner = 'TeamA'
  view.game!.winnerTeamId = 'team:blue'
  view.summary = null
  const result = await open(page,view)
  await expect(result.locator('.outcome')).toHaveText('对手获胜')
  await expect(result.locator('dd')).toHaveCount(0)
  await result.getByRole('button',{name:'对局战绩'}).click()
  const history = page.getByRole('dialog',{name:'对局战绩'})
  await expect(history).toBeVisible()
  await history.getByRole('button',{name:'关闭'}).click()
  await result.getByRole('button',{name:'关闭'}).click()
  await expect(result).toHaveCount(0)
  await page.getByRole('button',{name:'查看战果'}).click()
  await expect(result).toBeVisible()
  await page.route('**/api/rooms/981763/member',r => r.fulfill({status:204}))
  await result.getByRole('button',{name:'返回大厅'}).click()
  await expect(page.getByRole('button',{name:'快速开局'})).toBeVisible()
  expect(await page.evaluate(() => sessionStorage.getItem('card.seat'))).toBeNull()
})

test('单骑平局不泄露隐匿座位技能和战法',async ({page}) => {
  const view = finished()
  view.game!.winner = 'Draw'
  view.game!.players[1].identityConcealed = true
  const result = await open(page,view)
  await expect(result.locator('.outcome')).toHaveText('平局')
  const hidden = result.locator('article[data-seat="1"]')
  await expect(hidden).not.toContainText('赵云')
  await expect(hidden.locator('img,button')).toHaveCount(0)
})
