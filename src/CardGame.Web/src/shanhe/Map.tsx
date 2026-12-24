import { useEffect, useState } from 'react'
import { ArrowRight, Check, ChevronRight, Coins, Flag, Heart, LockKeyhole, ScrollText, Swords, Tent, Trophy } from 'lucide-react'
import { numerals, portrait } from '../art'
import { Modal } from '../Controls'
import { clean, read, report, tierLabel, useJourney } from './api'
import type { Combatant, Encounter, Expedition, Formation, Landmark, MapNode } from './protocol'
import { Decision } from './Rewards'
import { Market } from './Market'

const mapArt = '/art/Shanhe/Map/'
const icons = { Battle: Swords, EliteBattle: Swords, BossBattle: Trophy, Camp: Tent, Event: ScrollText, Shop: Coins }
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
    const rest = [optional && '可选战斗 ' + optional, arena && '擂台 ' + arena, extra && '追击 ' + extra].filter(Boolean)
    return '主线已完成，可直接挑战首领。' + (rest.length ? '本章还可挑战 ' + rest.join('、') + ' 场。' : '')
  }
}

function Face({ member }: { member: Combatant }) {
  const { profile } = useJourney()
  const g = member.general
  const health = g.baseHp + member.maxHpBonus
  const advantages = [
    ['护甲', member.initialArmor], ['起手', member.initialHandBonus], ['出杀', member.slashBonus],
    ['摸牌', member.drawBonus], ['伤害', member.extraDamage],
  ].filter(([, count]) => count).map(([title, count]) => title + ' +' + count)
  return <details className="sh-member">
    <summary>
      <img alt="" src={portrait(g.id, profile.prefs.skins, g.portraitKey)}/>
      <div><b>{member.boss && <em>主将</em>}{g.name}</b>
        <small>{[...g.skills, ...member.skills].map(skill => skill.name).join('　') || '无技能'}</small>
      </div>
      <span><Heart size={13}/>{member.hp ?? health}/{health}</span><ChevronRight size={15}/>
    </summary>
    {!!advantages.length && <p>{advantages.join('　')}</p>}
    {member.armorRecoveryPerRound > 0 && <p>每轮恢复 {member.armorRecoveryPerRound} 护甲
      {member.armorRecoveryCap > 0 && '，至多 ' + member.armorRecoveryCap + ' 点'}</p>}
    {!!member.equipment?.length && <p>初始装备　{member.equipment.join('、')}</p>}
    {[...g.skills, ...member.skills].map((s,i) => <p key={i}><b>{s.name}</b>　{s.description}</p>)}
  </details>
}

function Army({ army }: { army: Formation }) {
  const { profile } = useJourney()
  const next = army.transition
  return <div className="sh-armies">
    {army.terrain && <details className="sh-member">
      <summary>地形 · {army.terrain}<ChevronRight size={15}/></summary><p>{army.terrainRule}</p>
    </details>}
    <h4>敌军　{army.enemies.length} 人</h4>
    {army.enemies.map((row, i) => <Face member={row} key={i}/>)}
    {next && <details className="sh-member">
      <summary>
        <img src={portrait(next.general.id, profile.prefs.skins, next.general.portraitKey)} alt=""/>
        <div><b><em>二阶段</em>{next.general.name}</b><small>补牌 {next.drawCards} 张</small></div>
        <span><Heart size={13}/>{next.hp}/{next.maxHp}</span><ChevronRight size={15}/>
      </summary>
      <p>{army.enemies[next.enemyIndex]?.general.name}体力耗尽后原位换将，中断当前回合，改由首领开始新回合。</p>
      {!!next.equipment?.length && <p>自动装备　{next.equipment.join('、')}</p>}
      {next.general.skills.map(skill => <p key={skill.id ?? skill.name}><b>{skill.name}</b>　{skill.description}</p>)}
    </details>}
    {!!army.allies.length && <>
      <h4>同行友军</h4>
      {army.allies.map((row, i) => <Face member={row} key={i}/>)}
    </>}
  </div>
}

function Recon({ node, close, travel }: { node: MapNode; close: () => void; travel: () => void }) {
  const { view, busy } = useJourney()
  const [data, show] = useState<Encounter>()
  const [error, fail] = useState('')
  useEffect(() => {
    const cancel = new AbortController()
    const query = new URLSearchParams({ node: node.id, version: view.version })
    read<Encounter>('/preview?' + query, cancel.signal).then(show).catch(e => {
      if (!cancel.signal.aborted) fail(report(e))
    })
    return () => cancel.abort()
  }, [node.id, view.version])
  return <Modal title={node.name} close={close} size={'sh-encounter' + (node.kind === 'BossBattle' ? ' boss' : '')}>
    <div className="sh-recon">
      <section><div className="sh-kicker">{labels[node.kind]} · 战前侦察</div>
        <h2>{data?.name || clean(node.name)}</h2>
        {view.run && <small>{routeHint(view.run, node)}</small>}
        <p>{data?.story || node.description}</p>
        {data && <div className="sh-preview-reward">
          <b><Coins size={15}/>基础铜币 +{data.victoryGold}</b>
          {data.healAfterVictory > 0 && <b><Heart size={15}/>战后回复 {data.healAfterVictory} 点</b>}
          {data.rewardHints.map((line,i) => <small key={i}>{line}</small>)}
        </div>}
      </section>
      {data ? <Army army={data.formation}/> : <p>{error || '正在探查敌情…'}</p>}
    </div>
    <footer className="sh-actions">
      <button className="secondary" onClick={close}>返回地图</button>
      <button className="primary" disabled={busy || !data} onClick={travel}><Swords size={17}/>进入战斗</button>
    </footer>
  </Modal>
}

const initial = (run: Expedition) => run.nodes.find(n => n.available && n.mainline) || run.nodes.find(n => n.available)
const mapChapter = (run: Expedition) => initial(run)?.chapterNumber || run.chapterNumber || 1
const regionLabel = (run: Expedition) => run.activeChapterRouteId ?
  run.nodes[0]?.name.split(' · ')[0] : run.chapterNumber === mapChapter(run) && run.chapterTitle ? clean(run.chapterTitle) : '诸侯伐董'

export function HeroBar({ run, build, market }: { run: Expedition; build: () => void; market: () => void }) {
  const { setup, profile } = useJourney()
  const unlocked = run.hasPersistentMarket && run.isChapterMarketUnlocked && run.shopItems.length > 0 &&
    ['Map', 'Reward', 'NodeChoice'].includes(run.phase)
  const hero = setup.generals.find(g => g.id === run.playerGeneralId)
  return <section className="sh-hud">
    <button className="sh-hud-hero" onClick={build} aria-label="查看队伍">
      <img src={portrait(run.playerGeneralId, profile.prefs.skins, hero?.portraitKey)} alt=""/>
      <div><b>{run.playerName} <small>{numerals[run.playerRank - 1]}阶</small></b>
        <span><Heart size={15}/>{run.hp} / {run.maxHp}　<Coins size={16}/>{run.gold}</span></div>
      <ChevronRight size={17}/>
    </button>
    <div className="sh-hud-chapter">
      <small>第{numerals[mapChapter(run) - 1]}章　·　{tierLabel(!!run.sourceDifficultyId, run.difficulty, setup)}</small>
      <h2>{regionLabel(run)}</h2>
    </div>
    {run.activeChapterRouteId && <div className="sh-steps">
      <small>主线进度　{run.chapterProgress} / {run.chapterProgressTarget}</small>
      <div>{Array.from({ length: run.chapterProgressTarget }, (_, i) =>
        <i key={i} className={i < run.chapterProgress ? 'done' : ''}/>)}</div>
    </div>}
    <div className="sh-hud-actions">
      <button className="secondary sh-pack" onClick={build}>行囊</button>
      {run.hasPersistentMarket && <button className="sh-store-entry" onClick={market}
        disabled={!unlocked} title={run.isChapterMarketUnlocked ? '本章集市' : '主线进度达到 3 后开放'}>
        {unlocked ? <Coins size={18}/> : <LockKeyhole size={15}/>}集市
        {!run.isChapterMarketUnlocked && <small>进度 3 开放</small>}
      </button>}
    </div>
  </section>
}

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
    const y = 345 + (lane.indexOf(node) - (lane.length - 1) / 2) * Math.min(225, 500 / Math.max(1, lane.length - 1)) +
      (lane.length === 1 ? (column % 2 ? 54 : -45) : 0)
    return { node, mark: { name: node.name, cityId: column * 10 + lane.indexOf(node),
      image: 'city_2_' + (node.name === '村落' ? 6 : cities[node.kind]) + '.png',
      x: x - 68, y: y - 50, width: 136, height: 100 } }
  })
}

function Landmarks({ run, selected, select }: { run: Expedition; selected?: MapNode; select: (n: MapNode) => void }) {
  const done = (n: MapNode) => run.completedNodeIds.includes(n.id)
  const native = !!run.background
  const priority = (n: MapNode) => n.id === selected?.id ? 10 : n.available ? 6 :
    n.id === run.currentNodeId ? 4 : done(n) ? 2 : n.mainline ? 1 : 0
  const points = native ? Array.from(new Map(
    run.nodes.filter(n => n.landmark).sort((a,b) => priority(a) - priority(b))
      .map(n => [n.landmark!.image, { node: n, mark: n.landmark! }])).values()) :
    localRoute(run.nodes.filter(n => n.chapterNumber === mapChapter(run) || n.available))
  const backdrop = native ? mapArt + run.background : '/art/shanhe-map.png'
  return <div className="sh-atlas" style={{ backgroundImage: 'url("' + backdrop + '")' }}>
    {!native && <svg viewBox="0 0 1220 732" className="sh-paths" aria-hidden="true">
      {points.flatMap(({ node, mark }) => points.filter(p => node.nextNodeIds.includes(p.node.id)).map(next => {
        const x = mark.x + mark.width / 2, y = mark.y + mark.height / 2
        const right = next.mark.x + next.mark.width / 2, bottom = next.mark.y + next.mark.height / 2
        return <path key={node.id + next.node.id} className={done(node) ? 'done' : ''}
          d={['M', x, y, 'C', (x + right) / 2, y, (x + right) / 2, bottom, right, bottom].join(' ')}/>
      }))}
    </svg>}
    {points.map(({ node, mark }) => {
      const active = node.id === selected?.id
      const complete = done(node)
      const kind = node.kind
      const icon = kind === 'BossBattle' ? 'rogue_boss_icon' : 'rogue_event_icon' + (kind === 'Camp' ? 1 : kind === 'Event' ? 2 : 3)
      return <button key={node.id} aria-label={node.name} title={node.name} aria-pressed={active}
        className={'sh-site ' + (node.available ? 'open' : complete ? 'past' : 'locked') + (active ? ' chosen' : '')}
        style={{ left: mark.x / 12.2 + '%', top: mark.y / 7.32 + '%', width: mark.width / 12.2 + '%', height: mark.height / 7.32 + '%' }}
        onClick={() => select(node)}>
        <img className={'sh-site-view' + (native ? '' : ' local')} src={mapArt + mark.image} alt=""/>
        {(node.available || kind === 'BossBattle') && <img className="sh-site-icon" src={mapArt + icon + '.png'} alt=""/>}
        {(node.available || !native || active || complete) &&
          <span>{complete && <Check size={13}/>}{native ? routeTag(run,node) || labels[kind] : clean(node.name)}</span>}
      </button>
    })}
  </div>
}

function NodeDescription({ description }: { description: string }) {
  const [more, expand] = useState(false)
  if (description.length < 110) return <p>{description}</p>
  return <p>{more ? description : description.slice(0, 80) + '…'}{' '}
    <button className="sh-link" aria-expanded={more} onClick={() => expand(!more)}>{more ? '收起' : '展开详情'}</button>
  </p>
}

function Route({ run }: { run: Expedition }) {
  const { act, busy } = useJourney()
  const [current, setCurrent] = useState<string>()
  const [recon, inspect] = useState<MapNode>()
  const selected = run.nodes.find(n => n.id === current) ?? initial(run)
  const options = run.nodes.filter(n => n.available)
  const visit = async (n: MapNode) => {
    const result = await act({ operation: 'move', id: n.id })
    if (result?.run?.phase === 'Battle' && n.kind.endsWith('Battle')) await act({ operation: 'begin' })
  }
  return <div className="sh-route">
    <div className="sh-map"><Landmarks run={run} selected={selected} select={n => setCurrent(n.id)}/></div>
    <aside className="sh-travel">
      <p className="sh-kicker"><Flag size={16}/>可前往的地点</p>
      <div className="sh-destinations">{options.map(n => {
        const Icon = icons[n.kind]
        return <button key={n.id} aria-pressed={selected === n} onClick={() => setCurrent(n.id)}>
          <Icon size={17}/><span>{clean(n.name)}</span><small>{routeTag(run,n) || labels[n.kind]}</small></button>
      })}</div>
      {selected && <div className="sh-details">
        <small>{selected.landmark?.name || labels[selected.kind]}</small>
        <h2>{clean(selected.name)}</h2>
        {selected.available && <><NodeDescription key={selected.id} description={selected.description}/>
          {selected.kind.endsWith('Battle') && <p className="sh-notes">{routeHint(run,selected)}</p>}</>}
        {selected.available ? <button className="primary wide" disabled={busy}
          onClick={() => selected.kind.endsWith('Battle') ? inspect(selected) : visit(selected)}>
          {selected.kind.endsWith('Battle') ? '查看敌情' : '前往此地'}<ArrowRight size={19}/>
        </button> : <p className="sh-notes">{run.completedNodeIds.includes(selected.id) ? '已完成' :
          selected.requiredChapterProgress > run.chapterProgress ? '主线进度达到 ' + selected.requiredChapterProgress + ' 后开放' : '目前无法前往'}</p>}
      </div>}
      {run.storyText && <p className="sh-travel-log">{run.storyText}</p>}
    </aside>
    {recon && <Recon node={recon} close={() => inspect(undefined)} travel={() => visit(recon)}/>}
  </div>
}

export function ExpeditionScreen({ run, leave }: { run: Expedition; leave: () => void }) {
  const { act, busy, view } = useJourney()
  if (run.phase === 'Map') return <Route key={run.currentNodeId} run={run}/>
  if (run.phase === 'Battle' && run.pending) return <section className="sh-scroll sh-pending">
    <div className="sh-kicker">战前整备　·　已挑战 {run.pending.attemptNumber} 次</div>
    <h2>{run.currentName}</h2>
    <p>{run.storyText}</p>
    <Army army={run.pending}/>
    <button className="primary" disabled={busy} onClick={() => act({ operation: 'begin' })}>
      <Swords size={18}/>{run.pending.attemptNumber ? '重新挑战' : '进入战斗'}</button>
  </section>
  if (run.phase === 'Won' || run.phase === 'Lost') return <section className="sh-scroll sh-ending">
    <div className="sh-kicker">{run.campaignName}</div>
    <h2>{run.phase === 'Won' ? '山河已定' : '征程落幕'}</h2>
    <p>{run.endingText || run.storyText}</p>
    {run.completionBooks > 0 && <p>通关图册　+{run.completionBooks}　{view.settlementPending ? '待结算' : '已结算'}</p>}
    <div className="sh-counts"><span>出征武将<b>{run.playerName}</b></span>
      <span>经过地点<b>{run.completedNodeIds.length}</b></span><span>战斗胜利<b>{run.battles}</b></span></div>
    <button className="primary" onClick={leave}>返回山河图</button>
  </section>
  if (run.phase === 'NodeChoice' && run.currentKind === 'Shop' && !run.hasPersistentMarket)
    return <section className="sh-local-market"><Market run={run}/></section>
  return <Decision run={run}/>
}
