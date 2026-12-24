import { useState, type CSSProperties } from 'react'
import { ChevronRight } from 'lucide-react'
import { numerals, portrait } from '../art'
import { Modal } from '../Controls'
import { clean, tierLabel, useJourney } from './api'
import type { Expedition, Landmark, MapNode } from './protocol'
import { Decision, Settlement } from './Spoils'
import { BattleRetry, Recon } from './Encounter'
import { ExpeditionHud } from './ExpeditionHud'
import { DifficultyNotes } from './Difficulty'
import { Market } from './Market'
import { regions } from '../../../CardGame.Wpf/Assets/Data/shanhe-map-layouts.json'

const mapArt = '/art/Shanhe/Map/'
const labels = { Battle: '战斗', EliteBattle: '精英', BossBattle: '首领', Camp: '休整', Event: '奇遇', Shop: '集市' }

function routeTag(run: Expedition, node: MapNode) {
  if (!node.available) return ''
  if (node.extraChapterBattleIndex > 0) return '追击'
  if (!run.activeChapterRouteId) return ''
  if (node.mainline) return '主线'
  return ['Arena', 'OptionalBattle', 'OpeningBattle'].includes(node.chapterRole) ? '可选' : ''
}

function routeHint(run: Expedition, node: MapNode) {
  const tag = routeTag(run, node)
  if (tag === '追击') return '日行千里追加的战斗。可跳过，获胜照常结算战利品。'
  if (tag === '可选') return '可跳过这场战斗。获胜可得战利品，不推进主线。'
  if (tag === '主线') return node.chapterRole === 'OpeningBattle'
    ? '两处战场任选一处推进主线，另一处可稍后补战。' : '获胜后推进主线至第 ' + node.chapterProgressStep + ' 格。'
  if (node.kind === 'BossBattle' && run.activeChapterRouteId) {
    const optional = run.nodes.filter(n => routeTag(run,n) === '可选' && n.chapterRole !== 'Arena').length
    const arena = run.nodes.filter(n => n.available && n.chapterRole === 'Arena').length
    const extra = run.nodes.filter(n => routeTag(run,n) === '追击').length
    const rest = [optional && '可选战斗 ' + optional + ' 场', arena && '擂台 ' + arena + ' 场', extra && '追击 ' + extra + ' 场'].filter(Boolean)
    return '主线已完成，可直接挑战首领。' + (rest.length ? '另有' + rest.join('、') + '。' : '')
  }
}

const initial = (run: Expedition) => run.nodes.find(n => n.available && n.mainline) || run.nodes.find(n => n.available)
const mapChapter = (run: Expedition) => initial(run)?.chapterNumber || run.chapterNumber || 1
const regionLabel = (run: Expedition) => run.activeChapterRouteId ?
  run.nodes[0]?.name.split(' · ')[0] : run.chapterNumber === mapChapter(run) && run.chapterTitle ? clean(run.chapterTitle) : '诸侯伐董'

type Point = { node: MapNode; mark: Landmark }

// Local editions have a branching itinerary but no native region coordinates.
// Group nodes by predecessor depth so mutually exclusive branches stay readable.
function localRoute(nodes: MapNode[]) {
  const depth = new Map<string, number>()
  for (let pass = 0; pass < nodes.length; pass++) {
    for (const n of nodes) {
      const prior = nodes.filter(prev => prev.nextNodeIds.includes(n.id))
      depth.set(n.id, Math.max(0, ...prior.map(prev => (depth.get(prev.id) || 0) + 1)))
    }
  }
  const columns = Array.from(new Set(depth.values())).sort((a,b) => a - b)
  const cities = { Event: 3, Battle: 1, EliteBattle: 7, BossBattle: 8, Camp: 5, Shop: 2 }
  return nodes.map((node): Point => {
    const column = columns.indexOf(depth.get(node.id)!)
    const lane = nodes.filter(n => depth.get(n.id) === depth.get(node.id))
    const x = 130 + column * 960 / Math.max(1, columns.length - 1)
    const y = 328 + (lane.indexOf(node) - (lane.length - 1) / 2) * Math.min(195, 380 / Math.max(1, lane.length - 1)) +
      (lane.length === 1 ? (column % 2 ? 54 : -45) : 0)
    return { node, mark: { name: node.name, cityId: column * 10 + lane.indexOf(node),
      image: 'city_2_' + (node.name === '村落' ? 6 : cities[node.kind]) + '.png',
      x: x - 68, y: y - 50, width: 136, height: 100 } }
  })
}

// A city can host several successive objectives. Keep the physical location and
// the current action separate so revisiting it never moves the player marker.
function positions(run: Expedition) {
  const region = regions.find(row => row.background === run.background)
  if (!region) return localRoute(run.nodes.filter(n => n.chapterNumber === mapChapter(run) || n.available))
  const priority = (n: MapNode) => n.available ? n.mainline ? 5 : 4 :
    n.id === run.currentNodeId ? 3 : run.completedNodeIds.includes(n.id) ? 2 : 1
  const points = new Map<number, Point>()
  for (const node of run.nodes) {
    const mark = node.landmark
    if (!mark) continue
    const old = points.get(mark.cityId)
    if (!old || priority(old.node) < priority(node)) points.set(mark.cityId, { node, mark })
  }
  return [...region.cities, { ...region.arena, cityId: 0 }]
    .map(mark => points.get(mark.cityId) ?? { mark, node: undefined })
}

function Marker({ run, point }: { run: Expedition; point: Landmark }) {
  const { setup, profile } = useJourney()
  const hero = setup.generals.find(g => g.id === run.playerGeneralId)
  const x = point.x + point.width / 2
  const y = point.y + point.height / 2
  const nearTitle = x > 385 && x < 835 && y < 191
  return <div className="sh-wayfarer" style={{ left: (x + (nearTitle ? -54 : 0)) / 12.2 + '%',
    top: Math.max(nearTitle ? 129 : 75, y - 49) / 7.32 + '%' }} aria-label={'当前位置 · ' + point.name}>
    <img src={portrait(run.playerGeneralId, profile.prefs.skins, hero?.portraitKey)} alt={run.playerName}/>
  </div>
}

function RouteLines({ run, points }: { run: Expedition; points: Point[] }) {
  return <svg viewBox="0 0 1220 732" className="sh-paths" aria-hidden="true">
    {points.flatMap(({ node, mark }) => points.filter(p => node.nextNodeIds.includes(p.node.id)).map(next => {
      const x = mark.x + mark.width / 2, y = mark.y + mark.height / 2
      const right = next.mark.x + next.mark.width / 2, bottom = next.mark.y + next.mark.height / 2
      return <path key={node.id + next.node.id} className={run.completedNodeIds.includes(node.id) ? 'done' : ''}
        d={['M', x, y, 'C', (x + right) / 2, y, (x + right) / 2, bottom, right, bottom].join(' ')}/>
    }))}
  </svg>
}

function Landmarks({ run, select }: { run: Expedition; select: (node: MapNode) => void }) {
  const { busy } = useJourney()
  const points = positions(run)
  const available = run.phase === 'Map'
  const here = run.nodes.find(n => n.id === run.currentNodeId) ?? initial(run)
  const marker = here?.landmark ?? points.find(p => p.node === here)?.mark
  const native = !!run.background
  return <div className="sh-atlas">
    {!native && <RouteLines run={run} points={points.filter((p): p is Point => !!p.node)}/>}
    {points.map(({ node, mark }) => {
      const arena = node?.chapterRole === 'Arena'
      const boss = node?.kind === 'BossBattle'
      const active = !!node?.available
      const appear = active || here?.id === node?.id && run.phase !== 'Map' && !!node && !run.completedNodeIds.includes(node.id)
      const type = boss ? '3_2' : node?.kind === 'Camp' ? '1' : node?.kind === 'Event' ? '2' : '3'
      const role = node && routeTag(run, node)
      const label = node ? (native ? mark.name + ' · ' : '') + clean(node.name) : mark.name
      const style = { left: mark.x / 12.2 + '%', top: mark.y / 7.32 + '%', width: mark.width / 12.2 + '%', height: mark.height / 7.32 + '%' }
      const graphic = <>
        <img className={'sh-site-view' + (native ? '' : ' local')} src={mapArt + mark.image} alt="" draggable={false}/>
        {arena ? <span className="sh-arena">擂　台</span> :
          (appear || boss) && <img className={'sh-site-icon kind-' + type} src={node?.kind === 'Shop'
            ? mapArt + 'rogue_shop_btn.png' : mapArt + 'rogue_event_icon' + type + '.png'} alt="" draggable={false}/>}
        {native ? role && !arena && <small className={'sh-route-flag' + (node?.mainline ? ' lead' : '')}>{role}</small>
          : node && <span className="sh-place-label">{clean(node.name)}</span>}
      </>
      return available && active && node ?
        <button key={node.id} aria-label={label} title={label + (role ? ' · ' + role : '')}
          className="sh-site open" style={style} disabled={busy} onClick={() => select(node)}>{graphic}</button> :
        <div key={mark.image + ':' + mark.cityId} aria-hidden="true"
          className={'sh-site' + (appear ? ' visiting' : ' dormant')} style={style}>{graphic}</div>
    })}
    {marker && <Marker run={run} point={marker}/>}
  </div>
}

function Destinations({ run, select }: { run: Expedition; select: (node: MapNode) => void }) {
  const { busy } = useJourney()
  const order = (n: MapNode) => n.kind === 'BossBattle' ? 0 : n.mainline ? 1 : 2
  return <nav className="sh-legs" aria-label="可前往的地点">
    {run.nodes.filter(n => n.available).sort((a, b) => order(a) - order(b)).map(n =>
      <button key={n.id} disabled={busy} onClick={() => select(n)}>
        <b>{n.landmark?.name ?? labels[n.kind]}<small>{routeTag(run,n)}</small></b>
        <span>{clean(n.name)}<small>{routeHint(run, n) ?? n.description}</small></span><ChevronRight size={18}/>
      </button>)}
  </nav>
}

function Journal({ run, close, select }: { run: Expedition; close: () => void; select: (node: MapNode) => void }) {
  return <Modal title="行军路线" close={close} size="sh-route-book">
    <h3>第{numerals[mapChapter(run) - 1]}章　{regionLabel(run)}</h3>
    {run.activeChapterRouteId && <p>主线 {run.chapterProgress} / {run.chapterProgressTarget}　·　{
      run.isChapterMarketUnlocked ? '集市已开放' : '完成第二处奇遇后开放集市与擂台'}</p>}
    <Destinations run={run} select={node => { close(); select(node) }}/>
    {run.storyText && <p>{run.storyText}</p>}
  </Modal>
}

export const canVisitMarket = (run: Expedition) => run.hasPersistentMarket && run.isChapterMarketUnlocked &&
  run.shopItems.length > 0 && ['Map', 'Reward', 'NodeChoice'].includes(run.phase)

function Chapter({ run, journal, market }: { run: Expedition; journal: () => void; market: () => void }) {
  const { setup } = useJourney()
  const [levels, show] = useState(false)
  const chapter = mapChapter(run)
  const showProgress = !!run.activeChapterRouteId && run.chapterProgressTarget > 0
  const ready = run.chapterProgress >= run.chapterProgressTarget
  const progress = Math.min(1, run.chapterProgress / run.chapterProgressTarget)
  const tier = tierLabel(!!run.sourceDifficultyId, run.difficulty, setup)
  return <div className="sh-hud">
    <div className="sh-itinerary">
      <button onClick={journal} aria-label="行军路线" title="行军路线" disabled={run.phase !== 'Map'}>山河图 · {tier}</button>
      {!!run.sourceDifficultyId && <button className="sh-tier-info" aria-label="难度说明" title="难度说明"
        disabled={run.phase !== 'Map'} onClick={() => show(true)}>?</button>}
    </div>
    {levels && <DifficultyNotes level={run.difficulty} close={() => show(false)}/>}
    <section className="sh-chapter">
      <strong>第{numerals[chapter - 1]}章　{regionLabel(run)}</strong>
      {showProgress ? <div className={'sh-steps' + (ready ? ' ready' : '')} role="progressbar" aria-label="主线进度"
        aria-valuenow={run.chapterProgress} aria-valuemin={0} aria-valuemax={run.chapterProgressTarget}>
        <span className="sh-step-total">{run.chapterProgress} / {run.chapterProgressTarget}</span>
        <span className={'sh-step-fill' + (progress ? ' lit' : '')} style={{ width: progress * 100 + '%' }}/>
        {Array.from({ length: run.chapterProgressTarget - 1 }, (_, i) =>
          <i key={i} style={{ left: (i + 1) * 100 / run.chapterProgressTarget + '%' }}/>)}
        <img src={mapArt + 'rogue_boss_icon.png'} alt={ready ? '首领已开放' : '首领尚未开放'}/>
        <span className="sh-step-goal">{ready ? '迎战首领' : '击败首领通关章节'}</span>
      </div> : <small>已走过 {run.completedNodeIds.length} 处</small>}
    </section>
    <span className="sh-purse" aria-label={run.gold + ' 铜币'} title={run.gold + ' 铜币'}>{run.gold}</span>
    {canVisitMarket(run) && run.phase === 'Map' && <button className="sh-store-entry" onClick={market} aria-label="集市" title="集市">
      <img src={mapArt + 'rogue_shop_btn.png'} alt=""/>
    </button>}
  </div>
}

export function ExpeditionScreen({ run, leave, build, market, book }: {
  run: Expedition; leave: () => void; build: () => void; market: () => void; book: () => void
}) {
  const { act, busy, profile } = useJourney()
  const [recon, inspect] = useState<MapNode>()
  const [journal, browse] = useState(false)
  const move = async (node: MapNode) => {
    if (busy || !node.available || run.phase !== 'Map') return
    const next = await act({ operation: 'move', id: node.id })
    if (!next) return
    inspect(undefined)
    if (next.run?.phase === 'Battle' && node.kind.endsWith('Battle')) await act({ operation: 'begin' })
  }
  const select = (node: MapNode) => node.kind.endsWith('Battle') ? inspect(node) : void move(node)
  const backdrop = run.background ? mapArt + run.background : '/art/shanhe-map.png'
  const choice = run.phase === 'NodeChoice'
  return <section className={'sh-world' + (profile.prefs.effects ? ' with-effects' : '')}
    style={{ '--sh-region-art': 'url("' + backdrop + '")' } as CSSProperties}>
    <div className="sh-route">
      <div className="sh-map-scene" inert={run.phase !== 'Map'}>
        <Landmarks run={run} select={select}/>
        <Chapter run={run} journal={() => browse(true)} market={market}/>
        {run.phase === 'Map' && <div className="sh-portrait-travel">
          <h3>行军路线<span>{run.playerName}　体力 {run.hp} / {run.maxHp}</span></h3>
          <Destinations run={run} select={select}/>
        </div>}
        <ExpeditionHud run={run} build={build}/>
      </div>
      {run.phase === 'Map' && journal && <Journal run={run} close={() => browse(false)} select={select}/>}
      {run.phase === 'Map' && recon && <Recon node={recon} hint={routeHint(run, recon)}
        close={() => inspect(undefined)} travel={() => move(recon)}/>}
      {run.phase === 'Battle' && run.pending && <BattleRetry run={run}/>}
      {(run.phase === 'Lost' || run.phase === 'Won') && <Settlement run={run} leave={leave} book={book}/>}
      {choice && run.currentKind === 'Shop' && !run.hasPersistentMarket ?
        <div className="sh-stall-backdrop"><section className="sh-local-market"><Market run={run}/></section></div> :
        (choice || run.phase === 'Reward' || run.phase === 'OpeningSkillDraft') && <Decision run={run}/>}
    </div>
  </section>
}
