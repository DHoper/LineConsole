import type { BusinessHours } from '../api/autoReplyAPI';

/**
 * 時間欄位沒辦法填 24:00：結束填 00:00 就當成營業到半夜（存成 24:00）。
 * 結束比開始早＝營業到隔天，例如 18:00～02:00。
 */
export const toSaved = (hours: BusinessHours): BusinessHours => ({
    days: hours.days.map((d) => ({ ...d, ranges: d.ranges.map((r) => ({ ...r, end: r.end === '00:00' ? '24:00' : r.end })) })),
});

/** 存成 24:00 的，在時間欄位顯示成 00:00 */
export const shown = (time: string) => (time === '24:00' ? '00:00' : time);
