import { useRef, type ReactNode } from 'react'
import { ArrowDownUp, ChevronLeft, ChevronRight } from 'lucide-react'
import { CardFace, cardLabel } from './BattleCards'
import { moveCard, type DeliveryEditor, type EnhancementEditor, type ExchangeEditor, type StackEditor } from './game/arrangement'
import type { PaymentEditor } from './game/payment'
import type { ReserveEditor } from './game/reserve'
import type { Decision } from './game/useDecision'

function Stack({d,plan}: {d: Decision; plan: StackEditor}) {
  const dragged = useRef<number | undefined>(undefined)
  const {selected} = plan
  const row = selected != null && plan.top.includes(selected) ? 'top' : 'bottom'
  const position = selected == null ? -1 : plan[row].indexOf(selected)
  const canCross = !plan.bottomOnly && !plan.choosingBottom
  function move(id: number | undefined, dest: 'top' | 'bottom', index: number) {
    if (d.disabled || id == null) return
    d.arrangement.edit(moveCard(plan,id,dest,index))
  }
  function renderRow(key: 'top' | 'bottom') {
    return <div className="stack-row" onDragOver={e => e.preventDefault()}
      onDrop={e => { e.preventDefault(); move(dragged.current,key,plan[key].length) }}>
      <b>{key === 'top' ? '顶' : '底'}</b>
      {!plan[key].length && <span>拖入牌，或选择一张牌后点「换排」</span>}
      {plan[key].map((id,i) => {
        const card = d.materials.get(id)?.card
        const locked = i < plan.locked[key]
        return <button key={id} draggable={!locked && !d.disabled} disabled={locked || d.disabled}
          title={card ? cardLabel(card) : ''} aria-label={(key === 'top' ? '牌堆顶' : '牌堆底') + '第 ' + (i+1) + ' 张 ' + (card ? cardLabel(card) : '')}
          aria-pressed={id === selected} onClick={() => d.arrangement.edit({...plan,selected:selected === id ? undefined : id})}
          onDragStart={e => { dragged.current = id; e.dataTransfer.setData('text/plain','card'); e.dataTransfer.effectAllowed = 'move' }}
          onDragEnd={() => { dragged.current = undefined }}
          onDragOver={e => e.preventDefault()}
          onDrop={e => { e.preventDefault(); e.stopPropagation(); move(dragged.current,key,i) }}>
          <CardFace card={card ?? undefined}/>
        </button>
      })}
    </div>
  }
  return <>
    <p className="hint" role="status">
      <b>{d.prompt?.skillPrompt?.name ?? '排牌'}　</b>
      {plan.bottomOnly ? '从左向右，首张在最底。' : '左侧先摸或最靠近堆底。'}
      {plan.requiredTop != null && !plan.bottomOnly && ' 顶部 ' + plan.top.length + ' / ' + plan.requiredTop + ' 张。'}
    </p>
    <section className="card-stacks" aria-label="牌堆排序">
      {!plan.bottomOnly && renderRow('top')}
      {renderRow('bottom')}
    </section>
    <div className="action-options">
      <button disabled={d.disabled || position <= plan.locked[row]} onClick={() => move(selected,row,position-1)}>
        <ChevronLeft size={16}/>前移
      </button>
      {canCross && <button disabled={d.disabled || selected == null}
        onClick={() => move(selected,row === 'top' ? 'bottom' : 'top',Infinity)}><ArrowDownUp size={15}/>换排</button>}
      <button disabled={d.disabled || position < 0 || position >= plan[row].length-1} onClick={() => move(selected,row,position+1)}>
        后移<ChevronRight size={16}/>
      </button>
    </div>
  </>
}

function Reserve({d,plan}: {d: Decision; plan: ReserveEditor}) {
  const dragged = useRef<number | undefined>(undefined)
  const {hand,stars,selectedHand,selectedStars} = plan
  function row(title:string, ids:number[]) {
    return <div className="stack-row" role="group" aria-label={title}
      onDragOver={e => e.preventDefault()}
      onDrop={e => {
        e.preventDefault()
        const id = dragged.current
        if (id != null && !ids.includes(id)) d.selectCard(id)
        dragged.current = undefined
      }}>
      <b>{title}</b>
      {ids.map(id => {
        const card = d.materials.get(id)?.card
        if (!card) return null
        const disabled = d.disabled || !d.availableCards.includes(id)
        const label = cardLabel(card)
        return <button key={id} aria-pressed={d.selectedCards.includes(id)} aria-label={label}
          disabled={disabled} draggable={!disabled} title={label} onClick={() => d.selectCard(id)}
          onDragStart={e => { dragged.current=id; e.dataTransfer.setData('text/plain','card') }}
          onDragEnd={() => { dragged.current=undefined }}>
          <CardFace card={card}/>
        </button>
      })}
    </div>
  }
  return <>
    <p className="hint" role="status">
      <b>七星 · 仅你可见　</b>手牌换入 {selectedHand.length} 张　星取回 {selectedStars.length} 张
      <small>{plan.mode === 'exchange-stars' ? '手牌已选定，请取回等量的星' :
        '点选或拖动牌，两边等量后确认'}</small>
    </p>
    <section className="card-stacks exchange" aria-label="七星交换">
      {row('星',[...selectedHand,...stars.filter(id => !selectedStars.includes(id))])}
      {row('手牌',[...selectedStars,...hand.filter(id => !selectedHand.includes(id))])}
    </section>
  </>
}

function Exchange({d,plan}: {d:Decision; plan:ExchangeEditor}) {
  const {top,hand,selected} = plan
  const swapping = top.length > 0
  const preview = swapping && selected.length === 2
  function row(title:string, ids:number[]) {
    return <div className="stack-row" role="group" aria-label={title}>
      <b>{title}</b>
      {ids.map((source,i) => {
        const chosen = selected.includes(source)
        const shown = preview && chosen ? selected.find(id => id !== source)! : source
        const card = d.materials.get(shown)?.card
        if (!card) return null
        const label = title + '第 ' + (i+1) + ' 张 ' + cardLabel(card)
        return <button key={source} disabled={d.disabled || !d.availableCards.includes(source)}
          aria-pressed={chosen} aria-label={label} title={label} onClick={() => d.selectCard(source)}>
          <CardFace card={card}/>
        </button>
      })}
    </div>
  }
  return <>
    <p className="hint" role="status">
      <b>观虚 · 仅你可见　</b>
      {swapping ? preview ? '已预览原位交换，确认后生效' : '两排各选一张，牌堆顶从左到右依次摸取' :
        '选择三张同花色手牌弃置　' + selected.length + ' / 3'}
    </p>
    <section className="card-stacks exchange" aria-label="观虚选牌">
      {swapping && row('牌堆顶',top)}
      {row(plan.seatNumber + ' 号手牌',hand)}
    </section>
  </>
}

function Materials({d,plan}: {d: Decision; plan: DeliveryEditor | PaymentEditor}) {
  const ids = plan.kind === 'delivery' ? plan.cards : [...new Set([...plan.picks.keys(),...plan.previous])]
  const pileCards = ids.flatMap(id => {
    const m = d.materials.get(id)
    return m && m.zone !== 'Hand' && !(m.zone === 'Equipment' && m.seat === d.prompt?.playerSeat) ? [m] : []
  })
  return <>
    <div className="hint" role="status">
      <b>{d.prompt?.skillPrompt?.name}　</b>
      {plan.kind === 'delivery' ? <>已选 {plan.selected.length} / {plan.maximum} 张，请选择去向</> : <>
        {!!plan.previous.length && <>原有 {plan.previous.length} 张　</>}
        已选 {plan.selected.length} 张　
        {plan.allowed ? '可选 ' + (plan.allowed.join('、') || '0') + ' 张' :
          '需选 ' + (plan.minimum === plan.maximum ? plan.maximum : plan.minimum + '–' + plan.maximum) + ' 张'}
        <small>{d.prompt?.prompt}</small>
      </>}
    </div>
    {!!pileCards.length && <div className="available-materials">
      {pileCards.map(m => <button key={m.id} aria-label={m.label} title={m.label}
        disabled={d.disabled || !d.availableCards.includes(m.id)} aria-pressed={d.selectedCards.includes(m.id)}
        onClick={() => d.selectCard(m.id)}>
        {m.card && <CardFace card={m.card}/>}<span>{m.label.split(' · ')[0]}</span>
      </button>)}
    </div>}
    {(plan.kind === 'delivery' || plan.other.length > 0) && <div className="action-options">
      {plan.kind === 'delivery' && <button disabled={d.disabled} onClick={d.arrangement.selectAll}>全选</button>}
      {plan.kind === 'delivery' && plan.destinations.map(target => <button key={target.value}
        disabled={d.disabled || !d.arrangement.eligible.includes(target)} aria-pressed={target.value === plan.target}
        onClick={() => d.arrangement.chooseDestination(target.value)}>{target.name}</button>)}
      {d.actions.filter(a => plan.other.includes(a.id)).map(a =>
        <button key={a.id} className="decline" disabled={d.disabled} onClick={() => d.submitAction(a.id)}>{a.label}</button>)}
    </div>}
  </>
}

export function BattleArrangement({d, clock}: {d: Decision; clock?: ReactNode}) {
  const plan = d.arrangement.active
  if (!plan || plan.kind === 'take') return null
  if (plan.kind === 'focus') return <div className="decision" aria-label="当前操作" data-prompt={d.prompt?.kind}>
    <div className="hint" role="status">请选择本阶段的【武圣】目标</div>
    {clock}
    <div className="actions">
      <button className="primary" disabled={!d.canConfirm} onClick={d.confirm}>确定</button>
      {plan.offer && <button className="secondary" disabled={d.disabled}
        onClick={() => d.submitAction(plan.offer!.skip)}>取消</button>}
    </div>
  </div>
  const label = plan.kind === 'stack' ? '确认顺序' : plan.kind === 'delivery' ? '确认分配' :
    plan.kind === 'enhance' ? '确认效果' : plan.kind === 'reserve' ? '确认交换' :
    plan.kind === 'exchange' ? plan.top.length ? '确认交换' : '确认弃置' : '确认选牌'
  return <div className="decision arranging" aria-label="当前操作" data-prompt={d.prompt?.kind}>
    {plan.kind === 'stack' ? <Stack d={d} plan={plan}/> :
      plan.kind === 'enhance' ? <Enhancements d={d} plan={plan}/> :
      plan.kind === 'reserve' ? <Reserve d={d} plan={plan}/> :
      plan.kind === 'exchange' ? <Exchange d={d} plan={plan}/> : <Materials d={d} plan={plan}/>}
    {clock}
    <div className="actions">
      <button className="primary" disabled={!d.canConfirm} onClick={d.confirm}>{label}</button>
      <button className="secondary" disabled={d.disabled} onClick={d.clear}>重置</button>
      {plan.kind === 'enhance' && plan.finish && <button className="secondary" disabled={d.disabled}
        onClick={() => d.submitAction(plan.finish!)}>不再选择</button>}
      {plan.kind === 'exchange' && plan.finish && <button className="secondary" disabled={d.disabled}
        onClick={() => d.submitAction(plan.finish!)}>结束观看</button>}
      {plan.kind === 'reserve' && plan.skip && <button className="secondary" disabled={d.disabled}
        onClick={() => d.submitAction(plan.skip!)}>不交换</button>}
    </div>
  </div>
}

function Enhancements({d,plan}: {d: Decision; plan: EnhancementEditor}) {
  return <>
    <p className="hint" role="status">
      <b>{d.prompt?.skillPrompt?.name}　</b>选择本牌效果　{plan.selected.length} / {plan.maximum}
    </p>
    <div className="action-options">{plan.options.map(({label,bit}) => {
      const selected = plan.selected.includes(bit)
      return <button key={bit} aria-pressed={selected}
        disabled={d.disabled || (!selected && plan.selected.length >= plan.maximum)}
        onClick={() => d.arrangement.edit({...plan,selected:selected
          ? plan.selected.filter(i => i !== bit) : [...plan.selected,bit]})}>{label}</button>
    })}</div>
  </>
}
