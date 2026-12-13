import type { Broadcast } from '../api/broadcastsAPI';

export const audienceText = (b: Pick<Broadcast, 'audience' | 'segmentName' | 'segmentId'>) =>
    b.audience === 'All' ? '全部好友' : b.segmentName ? `分眾：${b.segmentName}` : '分眾（還沒選）';

/** 點擊率：點擊次數 ÷ 送出人數（同一個人點兩次算兩次，所以只是參考） */
export const clickRate = (clicks: number, sent: number) => (sent > 0 ? `${Math.round((clicks / sent) * 1000) / 10}%` : '—');

/** 給 datetime-local 用的本地時間字串：預設一小時後、整 10 分 */
export function defaultScheduleValue() {
    const d = new Date(Date.now() + 60 * 60 * 1000);
    d.setMinutes(Math.ceil(d.getMinutes() / 10) * 10, 0, 0);
    return toLocalInput(d);
}

export function toLocalInput(d: Date) {
    const pad = (n: number) => String(n).padStart(2, '0');
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
