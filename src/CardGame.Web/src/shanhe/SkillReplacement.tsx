import { useState } from 'react'
import { LockKeyhole } from 'lucide-react'
import { Modal } from '../Controls'
import { useJourney } from './api'
import type { Command, Expedition, Purchase, Reward } from './protocol'
import { rewardText } from './rewardText'
import './SkillReplacement.css'

// Use the same draft for story, post-battle and shopping rewards. The market
// may narrow the replaceable set even when another skill is visible in the HUD.
export function SkillReplacement({ run, command, reward, item, close }: {
  run: Expedition; command: Command; reward: Reward; item?: Purchase; close: () => void
}) {
  const { busy, act, setup } = useJourney()
  const [id, choose] = useState<string>()
  const printed = setup.generals.find(g => g.id === run.playerGeneralId)?.skills ?? []
  const eligible = run.extraSkills.filter(skill => !item || item.replaceableSkillIds.includes(skill.id))
  const selected = eligible.find(skill => skill.id === id)
  const incoming = reward.name.replace(/^(?:传习|技能)\s*·\s*/, '')
  const price = item ? [item.goldCost > 0 && item.goldCost + ' 铜币', item.hpCost > 0 && item.hpCost + ' 体力']
    .filter(Boolean).join('、') : ''
  return <Modal title="选择替换技能" close={close} size="sh-skill-replacement">
    <strong className="replace-incoming" title={rewardText(reward.description)}>{incoming}</strong>
    <p>技能槽已满，请选择一个技能替换。{price && '确认后支付 ' + price + '。'}</p>
    <div className="replacement-box">
      <div className="replacement-grid">
        {run.extraSkills.map(skill => {
          const locked = !eligible.includes(skill)
          return <button key={skill.id} aria-pressed={skill.id === id} onClick={() => choose(skill.id)}
            title={rewardText(skill.description)} disabled={busy || locked}>
            {skill.name}{locked && <LockKeyhole aria-label="不可替换"/>}
          </button>
        })}
        {printed.map(skill => <button key={skill.id ?? skill.name} disabled
          title={'自带技能，不可替换。\n' + rewardText(skill.description)}>
          {skill.name}<LockKeyhole aria-label="自带技能，不可替换"/>
        </button>)}
      </div>
      {selected && <p className="replacement-rule" tabIndex={0}>
        <b>【{selected.name}】 → 【{incoming}】</b>　{rewardText(reward.description)}
      </p>}
    </div>
    <div className="replacement-actions">
      <button aria-label="确认替换" disabled={!selected || busy} onClick={async () => {
        if (selected && await act({ ...command, replace: selected.id })) close()
      }}>确定</button>
      <button disabled={busy} onClick={close}>取消</button>
    </div>
  </Modal>
}
