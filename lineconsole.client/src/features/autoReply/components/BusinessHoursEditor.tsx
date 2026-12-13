import { Button, Grid, Switch, Tag, TimePicker } from 'antd';
import dayjs, { type Dayjs } from 'dayjs';
import { Plus, X } from 'lucide-react';

import { AUTO_REPLY_LIMITS, type BusinessDay, type BusinessHours, type TimeRange } from '../api/autoReplyAPI';
import { shown } from './businessHours';

/** 畫面上從週一排到週日（0＝週日） */
const ORDER = [1, 2, 3, 4, 5, 6, 0];
const NAMES = ['週日', '週一', '週二', '週三', '週四', '週五', '週六'];
const FORMAT = 'HH:mm';

const toDayjs = (time: string): Dayjs | null => (time ? dayjs(time, FORMAT) : null);
const fromDayjs = (v: Dayjs | null) => (v ? v.format(FORMAT) : '');

export default function BusinessHoursEditor({ value, onChange }: { value: BusinessHours; onChange: (value: BusinessHours) => void }) {
    const screens = Grid.useBreakpoint();
    const isMobile = screens.md === false;
    const days = ORDER.map((n) => value.days.find((d) => d.day === n) ?? { day: n, open: false, ranges: [] });
    const update = (day: number, patch: Partial<BusinessDay>) =>
        onChange({ days: days.map((d) => (d.day === day ? { ...d, ...patch } : d)).sort((a, b) => a.day - b.day) });
    const setRange = (d: BusinessDay, i: number, patch: Partial<TimeRange>) =>
        update(d.day, { ranges: d.ranges.map((r, k) => (k === i ? { ...r, ...patch } : r)) });

    return (
        <div className="space-y-2">
            {days.map((d) => (
                <div
                    key={d.day}
                    className={`flex flex-col gap-2 rounded-lg border px-3 py-2.5 sm:flex-row sm:items-start sm:gap-3 ${d.open ? 'border-gray-200 bg-white' : 'border-gray-100 bg-gray-50'}`}
                >
                    <div className="flex items-center gap-2 sm:w-28 sm:shrink-0 sm:pt-1">
                        <Switch
                            id={`day-${d.day}`}
                            checked={d.open}
                            onChange={(open) => update(d.day, { open, ranges: open && d.ranges.length === 0 ? [{ start: '10:00', end: '21:00' }] : d.ranges })}
                            aria-label={`${NAMES[d.day]}有營業`}
                        />
                        <label htmlFor={`day-${d.day}`} className="text-sm font-medium">
                            {NAMES[d.day]}
                        </label>
                        {!d.open && <span className="text-sm text-gray-500 sm:hidden">休息</span>}
                    </div>
                    {d.open ? (
                        <div className="flex min-w-0 flex-1 flex-col gap-2">
                            {d.ranges.map((r, i) => {
                                const overnight = r.end !== '' && r.start !== '' && shown(r.end) <= r.start;
                                return (
                                    <div key={i} className="flex flex-wrap items-center gap-2">
                                        <TimePicker
                                            format={FORMAT}
                                            allowClear={false}
                                            needConfirm={false}
                                            showNow={false}
                                            inputReadOnly={isMobile}
                                            className="w-28"
                                            placeholder="開始"
                                            aria-label={`${NAMES[d.day]}第 ${i + 1} 段開始`}
                                            value={toDayjs(r.start)}
                                            onChange={(v) => setRange(d, i, { start: fromDayjs(v) })}
                                        />
                                        <span className="text-gray-400">～</span>
                                        <TimePicker
                                            format={FORMAT}
                                            allowClear={false}
                                            needConfirm={false}
                                            showNow={false}
                                            inputReadOnly={isMobile}
                                            className="w-28"
                                            placeholder="結束"
                                            aria-label={`${NAMES[d.day]}第 ${i + 1} 段結束`}
                                            value={toDayjs(shown(r.end))}
                                            onChange={(v) => setRange(d, i, { end: fromDayjs(v) })}
                                        />
                                        {d.ranges.length > 1 && (
                                            <Button
                                                type="text"
                                                size="small"
                                                icon={<X size={16} />}
                                                aria-label={`刪除${NAMES[d.day]}第 ${i + 1} 段`}
                                                onClick={() => update(d.day, { ranges: d.ranges.filter((_, k) => k !== i) })}
                                            />
                                        )}
                                        {overnight && (
                                            <Tag color="purple" className="m-0">
                                                {shown(r.end) === '00:00' ? '到半夜' : '到隔天'}
                                            </Tag>
                                        )}
                                    </div>
                                );
                            })}
                            {d.ranges.length < AUTO_REPLY_LIMITS.rangesPerDay && (
                                <Button
                                    type="link"
                                    size="small"
                                    className="self-start px-0"
                                    icon={<Plus size={16} />}
                                    onClick={() => update(d.day, { ranges: [...d.ranges, { start: '17:00', end: '21:00' }] })}
                                >
                                    加一段（例如中午休息）
                                </Button>
                            )}
                        </div>
                    ) : (
                        <p className="m-0 hidden pt-1 text-sm text-gray-500 sm:block">休息</p>
                    )}
                </div>
            ))}
            <p className="m-0 text-xs text-gray-500">結束時間比開始早＝營業到隔天（例如 18:00～02:00）；結束填 00:00＝營業到半夜。</p>
        </div>
    );
}
