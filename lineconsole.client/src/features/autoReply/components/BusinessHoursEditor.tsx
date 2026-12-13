import { Plus, X } from 'lucide-react';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Switch } from '@/components/ui/switch';

import { AUTO_REPLY_LIMITS, type BusinessDay, type BusinessHours, type TimeRange } from '../api/autoReplyAPI';
import { shown } from './businessHours';

/** 畫面上從週一排到週日（0＝週日） */
const ORDER = [1, 2, 3, 4, 5, 6, 0];
const NAMES = ['週日', '週一', '週二', '週三', '週四', '週五', '週六'];


export default function BusinessHoursEditor({ value, onChange }: { value: BusinessHours; onChange: (value: BusinessHours) => void }) {
    const days = ORDER.map((n) => value.days.find((d) => d.day === n) ?? { day: n, open: false, ranges: [] });
    const update = (day: number, patch: Partial<BusinessDay>) =>
        onChange({ days: days.map((d) => (d.day === day ? { ...d, ...patch } : d)).sort((a, b) => a.day - b.day) });
    const setRange = (d: BusinessDay, i: number, patch: Partial<TimeRange>) =>
        update(d.day, { ranges: d.ranges.map((r, k) => (k === i ? { ...r, ...patch } : r)) });

    return (
        <div className="space-y-2">
            {days.map((d) => (
                <div key={d.day} className="flex flex-wrap items-start gap-3 rounded-md border px-3 py-2">
                    <div className="flex w-28 items-center gap-2 pt-1.5">
                        <Switch
                            id={`day-${d.day}`}
                            checked={d.open}
                            onCheckedChange={(open) => update(d.day, { open, ranges: open && d.ranges.length === 0 ? [{ start: '10:00', end: '21:00' }] : d.ranges })}
                            aria-label={`${NAMES[d.day]}有營業`}
                        />
                        <label htmlFor={`day-${d.day}`} className="text-sm font-medium">
                            {NAMES[d.day]}
                        </label>
                    </div>
                    {d.open ? (
                        <div className="flex flex-1 flex-col gap-2">
                            {d.ranges.map((r, i) => (
                                <div key={i} className="flex items-center gap-2">
                                    <Input
                                        type="time"
                                        className="w-32"
                                        aria-label={`${NAMES[d.day]}第 ${i + 1} 段開始`}
                                        value={r.start}
                                        onChange={(e) => setRange(d, i, { start: e.target.value })}
                                    />
                                    <span className="text-muted-foreground">～</span>
                                    <Input
                                        type="time"
                                        className="w-32"
                                        aria-label={`${NAMES[d.day]}第 ${i + 1} 段結束`}
                                        value={shown(r.end)}
                                        onChange={(e) => setRange(d, i, { end: e.target.value })}
                                    />
                                    {r.end !== '' && r.start !== '' && shown(r.end) <= r.start && (
                                        <span className="text-xs text-muted-foreground">{shown(r.end) === '00:00' ? '到半夜' : '到隔天'}</span>
                                    )}
                                    {d.ranges.length > 1 && (
                                        <Button
                                            type="button"
                                            variant="ghost"
                                            size="icon"
                                            className="h-8 w-8"
                                            aria-label={`刪除${NAMES[d.day]}第 ${i + 1} 段`}
                                            onClick={() => update(d.day, { ranges: d.ranges.filter((_, k) => k !== i) })}
                                        >
                                            <X className="h-4 w-4" />
                                        </Button>
                                    )}
                                </div>
                            ))}
                            {d.ranges.length < AUTO_REPLY_LIMITS.rangesPerDay && (
                                <Button
                                    type="button"
                                    variant="ghost"
                                    size="sm"
                                    className="self-start text-muted-foreground"
                                    onClick={() => update(d.day, { ranges: [...d.ranges, { start: '17:00', end: '21:00' }] })}
                                >
                                    <Plus className="h-4 w-4" />
                                    加一段（例如中午休息）
                                </Button>
                            )}
                        </div>
                    ) : (
                        <p className="pt-1.5 text-sm text-muted-foreground">休息</p>
                    )}
                </div>
            ))}
            <p className="text-xs text-muted-foreground">結束時間比開始早＝營業到隔天（例如 18:00～02:00）；結束填 00:00＝營業到半夜。</p>
        </div>
    );
}
