import { useState } from 'react'
import { Check, Shirt } from 'lucide-react'
import { skinChoice } from './art'
import { Modal } from './Controls'
import type { KnownGeneral } from './game/board'
import type { Profile } from './preferences'
import './skinPicker.css'

export function SkinPicker({ primary, secondary, profile }: {
  primary: KnownGeneral | null; secondary: KnownGeneral | null; profile: Profile
}) {
  const [open, setOpen] = useState<string>()
  const { prefs, update } = profile
  const heroes = [primary,secondary].flatMap(g => {
    if (!g?.id) return []
    const choice = skinChoice(g.id,prefs.skins,g.portraitKey)
    return choice.list.length ? [{ ...choice, id:g.id, name:g.name }] : []
  })
  if (!heroes.length) return null
  const active = heroes.find(h => h.id === open)
  return <>
    <button className="change-skin" type="button" aria-haspopup="dialog" aria-label="选择皮肤" title="选择皮肤"
      onClick={() => setOpen(heroes[0].id)}><Shirt aria-hidden="true"/></button>
    {active && <Modal size="archive-dialog table-skins" title="选择皮肤" close={() => setOpen(undefined)}>
      {heroes.length > 1 && <div className="skin-generals" role="group" aria-label="选择武将">
        {heroes.map(h => <button key={h.id} aria-pressed={active.id === h.id} onClick={() => setOpen(h.id)}>{h.name}</button>)}
      </div>}
      <div className="skin-grid" key={active.id} aria-label={active.name} role="group" style={{'--columns': Math.min(4,active.list.length)} as React.CSSProperties}>
        {active.list.map((s,i) =>
          <button type="button" key={s.id} aria-pressed={i === active.saved} title={s.name}
            onClick={() => {
              if (i !== active.saved) update({ skins:{...prefs.skins,[active.key]:s.id,[active.id]:s.id} })
              setOpen(undefined)
            }}>
            <span>{s.name}</span>
            <div><img loading="lazy" src={s.url} alt=""/>
              {i === active.saved && <b><Check size={14}/>使用中</b>}
            </div>
          </button>)}
      </div>
    </Modal>}
  </>
}
