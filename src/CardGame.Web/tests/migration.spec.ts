import { test, expect, type Page } from '@playwright/test'
import type { RoomReply } from '../src/game/protocol'
import type { Reply } from '../src/custom/model'

const click = (page:Page,name:string) => page.getByRole('button',{name,exact:true}).click()
const json = (name:string,body:unknown) => ({ name, mimeType:'application/json', buffer:Buffer.from(JSON.stringify(body)) })
const oldPlayer = { Seat:0, GeneralName:'江陵', Camp:'主公', IsHuman:true, IsAlive:true, CardsUsed:10,
  Responses:2, DamageDealt:3, DamageTaken:4, Recovery:1, RescueCards:0, Defeats:1 }
const legacy = { FormatVersion:1, Id:'A'.repeat(64), RecordedAtUtc:'2026-01-05T12:00:00Z', Mode:'五人身份', Outcome:0,
  Summary:{ TurnCount:12, Players:[oldPlayer,{...oldPlayer,Seat:1,GeneralName:'北风',IsHuman:false,IsAlive:false}] } }

test('历史战绩可从旧文件导入，按局去重并导出公开字段',async ({page}) => {
  await page.goto('/')
  await click(page,'对局战绩')
  const files=page.locator('.history-panel input[type=file]')
  await files.setInputFiles([
    json('match.json',{...legacy, privateInput:'discard me'}),
    json('old-backup.json',legacy),
    json('broken.json',{...legacy,Summary:{TurnCount:2,Players:[oldPlayer,oldPlayer]}}),
  ])
  await expect(page.getByRole('status')).toContainText('已导入 1 局，跳过重复、过大或无效记录 2 条')
  await page.reload()
  await click(page,'对局战绩')
  await expect(page.locator('.history-list button')).toHaveCount(1)
  await expect(page.locator('.match-stats tr.mine')).toContainText('江陵')
  const [download]=await Promise.all([page.waitForEvent('download'),click(page,'导出全部')])
  const stream=await download.createReadStream()
  let data=''
  stream.setEncoding('utf-8')
  for await (const chunk of stream) data+=chunk
  expect(data).not.toContain('discard me')
  expect(JSON.parse(data)).toMatchObject([{id:legacy.Id.toLowerCase(),outcome:'Win',summary:{turnCount:12}}])
  await files.setInputFiles(json('backup.json',JSON.parse(data)))
  await expect(page.getByRole('status')).toContainText('已导入 0 局')
})

test('图鉴按版本搜索、分页并显示原创立绘和不同版本的同名装备',async({page})=>{
  test.setTimeout(100000)
  const errors:string[]=[]
  page.on('pageerror',e=>errors.push(e.message))
  page.on('response',r=>{if(r.status()>=400)errors.push(r.url())})
  await page.goto('/')
  await click(page,'武将图鉴')
  const gallery=await (await page.request.get('/api/gallery')).json()
  expect(gallery.entries.length).toBeGreaterThan(1100)
  await expect(page.getByText(gallery.entries.length+' 位武将',{exact:true})).toBeVisible()
  const tiles=page.locator('.gallery-tile')
  for (const [width,height] of [[1366,768],[390,844],[844,390]]) {
    await page.setViewportSize({width,height})
    const overlap=await tiles.evaluateAll(items=>items.some((el,n)=>{
      const a=el.getBoundingClientRect()
      return a.width<60 || a.height<a.width || items.slice(n+1).some(other=>{
        const b=other.getBoundingClientRect()
        return a.x<b.right && a.right>b.x && a.y<b.bottom && a.bottom>b.y
      })
    }))
    expect(overlap, 'Overlapping portrait at '+width).toBe(false)
  }
  await page.setViewportSize({width:1366,height:768})
  const first=await tiles.first().getAttribute('data-general')
  await click(page,'下一页')
  await expect(tiles.first()).not.toHaveAttribute('data-general',first!)
  await page.getByLabel('搜索武将或技能').fill('羊徽瑜')
  await page.locator('[data-general="mobile:yang-hui-yu"]').click()
  await expect(page.locator('.showcase img')).toHaveAttribute('src',/^blob:/,{timeout:15000})
  await expect(page.locator('.general-reading b').first()).toBeVisible()
  const detail=page.locator('.gallery-details')
  for (const [width,height] of [[390,844],[320,620],[640,360],[844,390]]) {
    await page.setViewportSize({width,height})
    await expect(detail.getByLabel('下一位武将')).toBeInViewport({ratio:1})
    await expect(detail.getByLabel('关闭')).toBeInViewport({ratio:1})
  }
  await page.setViewportSize({width:1366,height:768})
  await page.keyboard.press('Escape')
  await expect(page.locator('.gallery-details')).toHaveCount(0)
  await expect(page.getByLabel('搜索武将或技能')).toHaveValue('羊徽瑜')
  // Some archived entries have image files, but the contents are a generic
  // "general" icon or a shared silhouette. Check the actual displayed portrait.
  for (const [id,art] of [
    ['mobile:shi-lv-yi', /^blob:/], ['mobile:shi-zhang-ren', /^blob:/],
    ['mobile:shi-huang-chong', /^blob:/], ['mobile:shi-chen-jiao', /^blob:/],
    ['card:chen-jiao', /^blob:/], ['mobile:shi-gao-xiang', /anniversary-gao-xiang/],
    ['mobile:shi-huang-quan', /ol-huang-quan/], ['mobile:shi-xiahou-ba', /official-mobile-xiahou-ba/],
  ] as const) {
    await page.getByLabel('搜索武将或技能').fill(id)
    const image = page.locator('[data-general="'+id+'"] img')
    await expect(image).toHaveAttribute('src',art,{timeout:15000})
    await image.evaluate(el=>(el as HTMLImageElement).decode())
  }
  // Escape in a focused search input clears the native query.
  await page.locator('.library-panel').getByLabel('关闭').click()
  await click(page,'对局规则')
  await click(page,'卡牌图鉴')
  const cards=page.locator('.card-glossary article')
  const index=await (await page.request.get('/api/card-index')).json()
  expect(index.length).toBeGreaterThan(100)
  await expect(cards).toHaveCount(index.length)
  const art=cards.locator('.card-picture')
  await expect(art).toHaveCount(index.length)
  await art.evaluateAll(items=>Promise.all(items.map(e=>(e as HTMLImageElement).decode())))
  const paths=await art.evaluateAll(items=>items.map(e=>e.getAttribute('src')))
  expect(paths).not.toContain('/art/Cards/GeneralWeapon.png')
  expect(new Set(paths.filter(p=>p?.startsWith('/cards/ink-'))).size).toBe(6)
  await page.getByLabel('搜索卡牌').fill('刑天破军斧')
  await expect(cards).toHaveCount(2)
  await expect(cards.first()).toContainText('神武再世')
  await expect(cards.last()).toContainText('山河图')
  expect(await art.evaluateAll(items=>items.map(e=>e.getAttribute('src')))).toEqual(Array(2).fill('/art/Cards/XingtianAxe.png'))
  await expect(cards.locator('.face-range')).toHaveCount(0)
  expect(errors).toEqual([])
})

test('自建武将保存后可在正式身份选将和发动技能，旧窗口和其他玩家无法改写',async ({page,browser})=>{
  test.setTimeout(120000)
  await page.goto('/')
  await click(page,'自定义')
  const before:Reply=await (await page.request.get('/api/custom')).json()
  expect(before.library.generals).toHaveLength(0)
  await click(page,'新建武将')
  await page.getByLabel('武将名称').fill('清川')
  await click(page,'自建技能')
  await page.getByLabel('技能名称').fill('乘流')
  await click(page,'追加效果')
  await page.getByRole('combobox',{name:'效果'}).last().selectOption('damage')
  await page.getByLabel('伤害属性').selectOption('fire')
  await page.getByRole('combobox',{name:'目标'}).selectOption('other')
  await click(page,'校验并预览')
  await expect(page.getByText(/已通过规则校验/)).toBeVisible()
  await click(page,'保存武将库')
  await expect(page.getByText(/已保存。/)).toBeVisible()
  const conflict=await page.request.post('/api/custom/save',{data:before.library,headers:{'If-Match':'"'+before.revision+'"'}})
  expect(conflict.status()).toBe(409)
  const guest=await browser.newContext({baseURL: new URL(page.url()).origin})
  try {
    const theirLibrary:Reply=await (await guest.request.get('/api/custom')).json()
    expect(theirLibrary.library.generals).toEqual([])
    const results=await guest.request.get('/api/custom/gallery')
    expect(await results.json()).toEqual([])
  } finally { await guest.close() }
  await page.reload()
  await expect(page.getByLabel('武将名称')).toHaveValue('清川')
  await click(page,'返回大厅')
  await click(page,'玩法大厅')
  await page.getByRole('checkbox',{name:'加入自定义武将'}).check()
  await page.getByLabel('身份',{exact:true}).selectOption('Lord')
  try {
    await click(page,'开始对局')
    await click(page,'自选武将')
    await expect(page.getByRole('button',{name:'返回候选'})).toBeVisible({timeout:45000})
    await page.getByLabel('筛选系列').selectOption('自定义')
    await expect(page.locator('.candidate')).toHaveCount(1)
    await page.getByLabel('搜索武将或技能').fill('乘流')
    await click(page,'清川')
    await click(page,'确认出征')
    await expect(page.locator('.fighter.self')).toContainText('清川',{timeout:20000})
    const skip=page.getByRole('button',{name:'跳过演出'})
    if(await skip.isVisible()) await skip.click()
    await page.getByRole('button',{name:/乘流/}).first().click({timeout:15000})
    await page.locator('.fighter.available:not(.self) .face').first().click()
    const [response]=await Promise.all([
      page.waitForResponse(r=>r.request().method()==='POST' && r.url().endsWith('/input')),
      click(page,'发动'),
    ])
    const result:RoomReply=await response.json()
    expect(result.accepted,result.error ?? '无法发动').toBeTruthy()
    expect(result.view.cues.some(c=>c.kind==='Skill' && c.label.includes('乘流'))).toBeTruthy()
    expect(result.view.game?.players.filter(p=>p.seat!==result.view.viewerSeat).every(p=>!p.hand?.length)).toBeTruthy()
    expect(result.view.summary).toBeFalsy()
  } finally {
    const connection=await page.evaluate(()=>JSON.parse(sessionStorage.getItem('card.seat') ?? 'null'))
    if(connection)await page.request.delete('/api/rooms/'+connection.roomId+'/member',{headers:{Authorization:'Bearer '+connection.token}})
  }
})
