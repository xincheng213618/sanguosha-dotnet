import { memo, useEffect, useMemo, useRef, useState } from 'react'
import { BookOpen, Check, ChevronLeft, ChevronRight, Copy, PencilLine, Plus, Search, Trash2, X } from 'lucide-react'
import { Modal } from '../Controls'
import { clean, formatDate, rarity, tierLabel, useJourney } from './api'
import { Mark } from './Rewards'
import { rewardText } from './rewardText'
import type { CodexNode, Command } from './protocol'

const title = ['研习路线', '引导任务', '征程记录']

function PlanActions() {
  const { view, busy, act } = useJourney()
  const { loadoutPlans: plans, selectedLoadoutPlanId: id } = view.profile
  const plan = plans.find(item => item.id === id)!
  const [name, setName] = useState('')
  const [dialog, show] = useState('')
  function edit(kind: string) {
    setName(kind === '重命名' ? plan.name : kind === '复制' ? (plan.name.slice(0, 20) + ' 副本') : '')
    show(kind)
  }
  const submit = async () => {
    const operation = dialog === '删除' ? 'plan-delete' : dialog === '重命名' ? 'plan-rename' : 'plan-create'
    if (await act({ operation, id, name, copy: dialog === '复制' })) show('')
  }
  return <>
    <div className="sh-plan-actions">
      <select aria-label="战法方案" disabled={busy} value={id}
        onChange={event => act({ operation: 'plan-select', id: event.target.value })}>
        {plans.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </select>
      {[['新建', Plus], ['复制', Copy], ['重命名', PencilLine], ['删除', Trash2]].map(([label, Icon], index) =>
        <button key={index} aria-label={label + '方案'} title={label + '方案'} className="icon"
          disabled={busy || (index < 2 && plans.length >= 8) || (index === 3 && plans.length < 2)}
          onClick={() => edit(String(label))}><Icon/></button>)}
    </div>
    {dialog && <Modal title={dialog + '方案'} size="sh-ledger" close={() => show('')}>
      <form onSubmit={event => { event.preventDefault(); void submit() }}>
        {dialog === '删除' ? <p>确认删除「{plan.name}」？已研习的战法将保留。</p> :
          <input aria-label="方案名称" autoFocus placeholder="输入方案名称" value={name} maxLength={24}
            onChange={event => setName(event.target.value)}/>}
        <button className="primary wide" disabled={busy || (dialog !== '删除' && !name.trim())}>确认{dialog}</button>
      </form>
    </Modal>}
  </>
}

function route(entries: CodexNode[], target: CodexNode, unlocked: string[]) {
  const all = new Map(entries.map(e => [e.id, e]))
  const visited = new Set<number>()
  const nodes: CodexNode[] = []
  const add = (item: CodexNode) => {
    if (unlocked.includes(item.key) || visited.has(item.id)) return
    visited.add(item.id)
    for (const parent of [...item.parents, ...item.conditions]) add(all.get(parent)!)
    nodes.push(item)
  }
  add(target)
  return nodes
}

const lanes = ['攻击', '防御', '爆发', '反击', '成长']
const numbers = '零一二三四五六七八九'
function numeral(value: number) {
  const ten = Math.floor(value / 10)
  return (ten ? (ten === 1 ? '' : numbers[ten]) + '十' : '') + (value % 10 ? numbers[value % 10] : '')
}

const tactic = (n: CodexNode) => n.rewardType.endsWith('战法')
function Seal({ node, lazy }: { node: CodexNode; lazy?: boolean }) {
  const icon = <Mark name={node.name} id={node.runtimeId} icon={node.icon} kind={node.cardKind} lazy={lazy}/>
  if (!tactic(node)) return icon
  return <span className={'sh-codex-seal grade-' + node.rarity}
    style={{ backgroundImage: 'url(/art/Wushuang/rogue_zhanfa_bg_' + (node.rarity || 1) + '.png)' }}>
    {node.rewardType === '随机战法' ? <strong>?</strong> : icon}
  </span>
}

function SlotPicker({ slot, close }: { slot: number; close: () => void }) {
  const { view, setup, available, busy, act, selection } = useJourney()
  const book = view.profile
  const active = book.equippedTacticIds[slot]
  const maximum = setup.slotRarities[slot]
  const items = setup.codex.filter(n => n.runtimeId && tactic(n) && n.rarity <= maximum &&
    available?.nodes.includes(n.id) && book.unlockedRewardIds.includes(n.key) &&
    (n.runtimeId === active || !book.equippedTacticIds.includes(n.runtimeId)))
  const [choice, choose] = useState<number>()
  const [replace, confirm] = useState(false)
  const current = setup.codex.find(n => n.runtimeId === active && active)
  const selected = items.find(n => n.id === choice) ?? items.find(n => n.runtimeId === active) ?? items[0]
  const equip = async () => {
    if (selected && await act({ operation: 'equip', slot, id: String(selected.id), ...selection })) close()
  }
  return <Modal title="装备初始战法" close={close} size="sh-loadout-picker sh-ledger">
    <p>第 {slot + 1} 位可装备{rarity[maximum]}及以下战法</p>
    {!items.length && !active ? <div className="sh-pick-empty">
      <p>{available ? '暂无可装备的战法。可先在山河册研习，或选择其他品质的槽位。' : '正在整理已研习的战法…'}</p>
      <button className="sh-red-button" onClick={close}>返回山河册</button>
    </div> : <div className="sh-pick-body">
      <div className="sh-pick-list">
        {items.map(n => <button key={n.id} aria-pressed={selected === n} onClick={() => choose(n.id)}>
          <span>{n.name}</span><Seal node={n}/>
        </button>)}
        {!items.length && <p>{available ? '当前战法在本篇章不生效，可卸下后调整方案。' : '正在整理已研习的战法…'}</p>}
      </div>
      <section>
        {selected && <>
          <div className={'row grade-' + selected.rarity}>
            <Seal node={selected}/><div><b>{selected.name}</b><small>{rarity[selected.rarity]}战法</small></div>
          </div>
          <p>{rewardText(selected.description)}</p>
        </>}
        {current && current !== selected && <p>当前装备　{current.name}</p>}
        <footer>
          {active && <button className="sh-link" disabled={busy}
            onClick={async () => { if (await act({ operation:'remove', slot })) close() }}>卸下战法</button>}
          {!!selected && selected.runtimeId !== active && <button className="sh-red-button" disabled={busy}
            onClick={() => active ? confirm(true) : equip()}>{active ? '替换' : '装备'}</button>}
        </footer>
      </section>
    </div>}
    {replace && selected && <Modal title="替换战法" size="sh-ledger" close={() => confirm(false)}>
      <p>将第 {slot + 1} 位的「{current?.name}」替换为「{selected.name}」？</p>
      <button className="sh-red-button" disabled={busy} onClick={equip}>确认替换</button>
    </Modal>}
  </Modal>
}

// Hover changes only the detail pane. Keep the research graph and its connections intact.
const CodexTree = memo(function CodexTree({ word, search, selected, select: pin, preview: show }: {
  word: string; search: (word: string) => void; selected?: CodexNode;
  select: (node: CodexNode | undefined) => void; preview: (node?: CodexNode) => void
}) {
  const { view, setup } = useJourney()
  const select = (node?: CodexNode) => { pin(node); show(undefined) }
  const preview = (node?: CodexNode) => { if (!selected) show(node) }
  const entries = setup.codex
  const scroller = useRef<HTMLDivElement>(null)
  const layers = Math.max(...entries.map(n => n.layer))
  const index = useMemo(() => new Map(entries.map(n => [n.id, n])), [entries])
  const owned = new Set(view.profile.unlockedRewardIds)
  const planned = new Set(selected && route(entries, selected, view.profile.unlockedRewardIds).map(n => n.id))
  const matches = (value: string) => entries.filter(n => (n.name + n.rewardType).includes(value.trim()))
  const hits = word.trim() ? matches(word) : []
  const go = (n: CodexNode) => {
    const field = scroller.current
    const hit = field?.querySelector<HTMLElement>('[data-entry="' + n.id + '"]')
    if (field && hit) field.scrollLeft = hit.offsetLeft - field.clientWidth / 2
    select(n)
  }
  const find = (step: number) => {
    if (!hits.length) {
      const field = scroller.current
      if (field) field.scrollLeft += step * field.clientWidth * .8
      return
    }
    const pos = selected ? hits.indexOf(selected) : -1
    go(hits[pos < 0 ? 0 : (pos + step + hits.length) % hits.length])
  }
  useEffect(() => {
    const field = scroller.current!
    const wheel = (e: WheelEvent) => {
      if (e.ctrlKey || e.shiftKey || Math.abs(e.deltaX) >= Math.abs(e.deltaY)) return
      const from = field.scrollLeft
      field.scrollLeft += e.deltaY * (e.deltaMode === 1 ? 18 : 1)
      if (field.scrollLeft !== from) e.preventDefault()
    }
    field.addEventListener('wheel', wheel, { passive:false })
    return () => field.removeEventListener('wheel', wheel)
  }, [])
  return <div className="sh-codex">
    <div className="sh-book-search">
      <Search size={16}/><input type="search" aria-label="搜索研习条目" value={word} placeholder="搜索战法、技能或装备"
        onKeyDown={e => { if (e.key === 'Enter') find(e.shiftKey ? -1 : 1) }}
        onChange={e => {
          const value = e.target.value
          search(value)
          const first = value.trim() && matches(value)[0]
          if (first) go(first)
          else select(undefined)
        }}/>
      <small>{word.trim() ? hits.length + ' 项' : entries.filter(n => owned.has(n.key)).length + ' / ' + entries.length}</small>
      <button className="icon" aria-label="上一项" onClick={() => find(-1)}><ChevronLeft/></button>
      <button className="icon" aria-label="下一项" onClick={() => find(1)}><ChevronRight/></button>
    </div>
    <div className="sh-branches">{lanes.map(lane => <b key={lane}>{lane}</b>)}</div>
    <div className="sh-tree-scroll" ref={scroller} onScroll={() => preview()}>
      <div className="sh-tree" style={{ width: 'max(' + layers * 87 + 'px,' + (layers / 5 * 100) + '%)' }}>
        <svg viewBox={'0 0 ' + layers * 100 + ' 500'} preserveAspectRatio="none" aria-hidden="true">
          {entries.flatMap(n => Array.from(new Set([...n.parents, ...n.conditions])).map(id => {
            const prior = index.get(id)!
            const start = prior.layer * 100 - 50, end = n.layer * 100 - 50
            return <path key={id + '-' + n.id} d={`M${start} ${prior.lane * 100 - 50} H${(start + end) / 2} V${n.lane * 100 - 50} H${end}`}
              className={(owned.has(n.key) ? 'owned' : planned.has(n.id) ? 'planned' : '') +
                (n.conditions.includes(id) ? ' conditional' : '')}/>
          }))}
        </svg>
        {Array.from({ length: layers }, (_, i) =>
          <em key={i} style={{ left: (i+.5)*100/layers + '%' }}>{numeral(i+1)}</em>)}
        {entries.map(n => {
          const known = owned.has(n.key)
          const near = [...n.parents, ...n.conditions].every(id => owned.has(index.get(id)!.key))
          return <button key={n.id} data-entry={n.id} data-kind={n.rewardType} aria-label={n.name}
            aria-pressed={selected === n} style={{ top:(n.lane-.5)*20+'%', left:(n.layer-.5)*100/layers+'%' }}
            onClick={() => select(selected === n ? undefined : n)}
            onPointerMove={e => { if (e.pointerType === 'mouse' && !e.buttons) preview(n) }} onPointerLeave={() => preview()}
            onFocus={e => { if (e.currentTarget.matches(':focus-visible')) preview(n) }} onBlur={() => preview()}
            className={'grade-' + n.rarity + (known ? ' owned' : planned.has(n.id) ? ' planned' : '') +
              (word.trim() && !hits.includes(n) ? ' muted' : '')}>
            {n.rewardType === '技能' ? <b>{n.name}</b> : <><Seal node={n} lazy/><b>{n.rewardType === '随机战法' ? '随机战法' : n.name}</b></>}
            {known ? <small><Check size={12}/></small> : near && <small><BookOpen/>{n.cost}</small>}
          </button>
        })}
      </div>
    </div>
  </div>
})

function EntryInfo({ node, pinned, close, slot, chooseSlot }: {
  node: CodexNode; pinned: boolean; close: () => void; slot: number; chooseSlot: (n:number) => void
}) {
  const { view, setup, available, selection, busy, act } = useJourney()
  const book = view.profile
  const [confirm, prompt] = useState<Command>()
  const path = route(setup.codex, node, book.unlockedRewardIds)
  const cost = path.reduce((sum, n) => sum + n.cost, 0)
  const known = !path.length
  const equipped = node.runtimeId ? book.equippedTacticIds.indexOf(node.runtimeId) : -1
  const usable = available?.nodes.includes(node.id)
  const firstFit = setup.slotRarities.findIndex((r,i) => r >= node.rarity && !book.equippedTacticIds[i])
  const fits = setup.slotRarities[slot] >= node.rarity
  // Prefer an empty compatible slot before offering to replace a carried tactic.
  const target = fits && (!book.equippedTacticIds[slot] || firstFit < 0) ? slot : firstFit
  const unlock = () => prompt({ operation: 'unlock', id: String(node.id), ...selection })
  const equip = async () => {
    const request: Command = { operation: 'equip', id: String(node.id), slot:target, ...selection }
    if (book.equippedTacticIds[target]) prompt(request)
    else if (await act(request)) chooseSlot(target)
  }
  return <aside className={'sh-entry-info grade-' + node.rarity + (pinned ? ' pinned' : '')} aria-live="polite">
    {pinned && <button className="icon" aria-label="收起条目" onClick={close}><X/></button>}
    <div className="row"><Seal node={node}/>
      <div><h3>{node.name}</h3><small>{rarity[node.rarity]} · {node.rewardType}　{known ? '已研习' : '未研习'}</small></div>
    </div>
    <p>{rewardText(node.description)}</p>
    {!known && <p className="sh-entry-cost">本项 {node.cost} 图册{path.length > 1 && '　含前置共 ' + cost + ' 图册'}</p>}
    {pinned && !known && path.length > 1 && <details>
      <summary>查看前置路线 · {path.length - 1} 项</summary>
      <p>{path.slice(0,-1).map(n => n.name).join(' → ')}</p>
    </details>}
    {!usable ? <p>{available ? '此篇章暂未开放该条目。' : '正在核对篇章…'}</p> :
      !pinned ? <small>点选查看{known ? '详情' : '研习路线'}</small> :
        !known ? <>
          <button className="sh-red-button" disabled={busy || book.books < cost} onClick={unlock}>研习路线 · {cost} 图册</button>
          {book.books < cost && <small>还需 {cost - book.books} 图册</small>}
        </> :
        !tactic(node) ? <p>下次出征可在集市或奖励中获得。</p> :
        equipped >= 0 ? <button className="sh-red-button" disabled={busy}
          onClick={() => act({ operation:'remove', slot:equipped })}>卸下战法</button> :
        target < 0 ? <p>请在左侧选择相应品质的战法槽位替换。</p> :
          <button className="sh-red-button" disabled={busy} onClick={equip}>装备至第 {target + 1} 位</button>}
    {confirm && <Modal title={confirm.operation === 'unlock' ? '研习路线' : '替换战法'} size="sh-ledger" close={() => prompt(undefined)}>
      <p>{confirm.operation === 'unlock' ?
        '研习「' + node.name + '」及尚未研习的前置条目，共消耗 ' + cost + ' 图册。' :
        '将第 ' + (target + 1) + ' 位的战法替换为「' + node.name + '」？'}</p>
      <button className="sh-red-button" disabled={busy}
        onClick={async () => { if (await act(confirm)) prompt(undefined) }}>确认{confirm.operation === 'unlock' ? '研习' : '替换'}</button>
    </Modal>}
  </aside>
}

function Research() {
  const { view, setup, available, selection } = useJourney()
  const book = view.profile
  const [selected, select] = useState<CodexNode>()
  const [over, preview] = useState<CodexNode>()
  const [slot, chooseSlot] = useState(0)
  const [pick, picker] = useState(false)
  const [word, search] = useState('')
  const [help, explain] = useState(false)
  const equipped = book.equippedTacticIds.map(id => id ? setup.codex.find(n => n.runtimeId === id) : undefined)
  const hidden = equipped.filter(n => n && !available?.nodes.includes(n.id))
  const node = selected || over
  const clear = () => { select(undefined); preview(undefined) }
  useEffect(() => {
    if (!selected) return
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && !document.querySelector('.sh-book dialog[open]')) {
        event.preventDefault()
        select(undefined)
        preview(undefined)
      }
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [selected])
  return <div className="sh-library">
    <section className="sh-loadout">
      <PlanActions/>
      <div className="sh-slots">{equipped.map((entry,i) => {
        const level = setup.slotRarities[i]
        return <button key={i} className={'grade-' + level} data-equipped={!!entry}
          aria-label={'槽位 ' + (i+1) + ' ' + rarity[level]} aria-pressed={slot === i}
          title={entry ? entry.name : rarity[level] + '及以下战法'} onClick={() => { clear(); chooseSlot(i); picker(true) }}>
          <span>{entry ? <Seal node={entry}/> : <Plus/>}</span>
          <small>{entry ? entry.name : rarity[level] + '战法'}</small>
        </button>
      })}</div>
      <button className="sh-folio-help" onClick={() => explain(true)}>{hidden.length && available ? hidden.length + ' 项未生效' : '装备初始战法'}　?</button>
    </section>
    <CodexTree word={word} search={search} selected={selected} select={select} preview={preview}/>
    {node && <EntryInfo key={node.id} node={node} pinned={!!selected} close={clear} slot={slot} chooseSlot={chooseSlot}/>}
    {pick && <SlotPicker slot={slot} close={() => picker(false)}/>}
    {help && <Modal title="山河册说明" size="sh-ledger" close={() => explain(false)}>
      <div className="sh-guide">
        <h3>{clean(setup.editions.find(e => e.id === selection.edition)!.name)}</h3>
        <p>滚动横向路线，点选条目可查看解锁条件。确认研习会消耗图册，并一同解锁所需的前置条目。</p>
        <p>选择左侧战法槽，装备已研习且符合该槽品质的战法。技能与装备解锁后进入可获得的奖励池。</p>
        <p>已出征的队伍保留原行装。切换或编辑方案只影响新的征程。</p>
        {!!hidden.length && <p>本篇章会跳过{hidden.map(n => '【' + n!.name + '】').join('、')}。</p>}
      </div>
    </Modal>}
  </div>
}

function Tasks() {
  const { view, setup } = useJourney()
  const [stage, filter] = useState(0)
  const claimed = view.profile.tasks.filter(item => item.claimed).length
  return <div className="sh-tasks">
    <div className="sh-register">
      <b>引导任务</b>
      <p>已领取 {claimed} / {setup.tasks.length} 项</p>
      <small>在 2026 配置篇达成任务后，图册自动入账。</small>
      <nav>{[0, ...new Set(setup.tasks.map(t => t.stage))].map(n =>
        <button key={n} aria-pressed={stage === n} onClick={() => filter(n)}>{n ? '第' + numeral(n) + '阶段' : '全部'}</button>)}</nav>
    </div>
    <div className="sh-register-pages" key={stage}>
      {setup.tasks.filter(t => !stage || t.stage === stage).map(t => {
        const item = view.profile.tasks.find(i => i.sourceId === t.sourceId)!
        return <article key={t.sourceId}>
          <div><b>{t.name}</b><p>{t.description}</p>
            <small>{item.claimed ? '已领取' : t.requiresScore ? '暂未开放战绩分统计' :
              Math.min(t.requiredCount, item.completed) + ' / ' + t.requiredCount}</small></div>
          <strong><BookOpen size={16}/>{t.bookReward}</strong>
        </article>
      })}
    </div>
  </div>
}

function Records() {
  const { view, setup } = useJourney()
  const records = [...view.profile.runRecords].sort((a, b) => b.completedAtUtc.localeCompare(a.completedAtUtc))
  const [won, winners] = useState(false)
  const successes = records.filter(r => r.won)
  return <div className="sh-tasks">
    <div className="sh-register">
      <b>征程记录</b>
      <p>最近 {records.length} 次征程　通关 {successes.length} 次</p>
      {setup.maximumRunRecords && <small>最多保留 {setup.maximumRunRecords} 次</small>}
      <nav>
        <button aria-pressed={!won} onClick={() => winners(false)}>全部</button>
        <button aria-pressed={won} onClick={() => winners(true)} disabled={!successes.length}>仅看通关</button>
      </nav>
    </div>
    <div className="sh-register-pages" key={Number(won)}>
      {!records.length && <p>征程结束后，将在此记录沿途战绩与所得图册。</p>}
      {(won ? successes : records).map(item => <article key={item.expeditionKey}>
        <div><b>{item.won ? '通关' : '结束'}　{item.playerGeneralName} · {item.campaignName}</b>
          <p>{item.endingText}</p>
          <small>{formatDate(item.completedAtUtc)}　{tierLabel(!!item.sourceDifficultyId, item.difficulty, setup)} ·
            {item.completedNodes} 处地点 · {item.battles} 场战斗</small>
        </div>
        <strong><BookOpen size={16}/>+{item.booksEarned}</strong>
      </article>)}
    </div>
  </div>
}

export function Book({ close, initialTab = 0 }: { close: () => void; initialTab?: number }) {
  const { view } = useJourney()
  const [tab, change] = useState(initialTab)
  return <Modal title="山河册" close={close} size="sh-book">
    <div className="sh-folio">
      <header>
        <nav className="sh-tabs">{title.map((name,i) =>
          <button key={name} aria-pressed={tab === i} disabled={!i && !!view.battle} onClick={() => change(i)}>{name}</button>)}</nav>
        <b><BookOpen size={19}/>{view.profile.books} 图册</b>
      </header>
      <div className="sh-leaves">
        <h2>山河册</h2>
        {tab === 0 ? <Research/> : tab === 1 ? <Tasks/> : <Records/>}
      </div>
    </div>
  </Modal>
}
