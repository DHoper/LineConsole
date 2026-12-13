import { Tag } from 'antd';

import type { Broadcast, BroadcastStatus } from '../api/broadcastsAPI';

const STYLES: Record<BroadcastStatus, { label: string; color: string }> = {
    Draft: { label: '草稿', color: 'default' },
    Scheduled: { label: '已預約', color: 'blue' },
    Sending: { label: '發送中', color: 'processing' },
    Sent: { label: '已發送', color: 'green' },
    Failed: { label: '發送失敗', color: 'red' },
};

/** 已發送但有一部分沒送出去，也要看得出來 */
export default function BroadcastStatusBadge({ broadcast }: { broadcast: Pick<Broadcast, 'status' | 'failedCount'> }) {
    const s = STYLES[broadcast.status];
    const partial = broadcast.status === 'Sent' && broadcast.failedCount > 0;
    return (
        <Tag color={partial ? 'orange' : s.color} style={{ marginInlineEnd: 0 }}>
            {partial ? '部分送出' : s.label}
        </Tag>
    );
}
