import { Badge } from '@/components/ui/badge';

import type { Broadcast, BroadcastStatus } from '../api/broadcastsAPI';

const STYLES: Record<BroadcastStatus, { label: string; className: string }> = {
    Draft: { label: '草稿', className: 'bg-muted text-muted-foreground border-transparent' },
    Scheduled: { label: '已預約', className: 'bg-blue-100 text-blue-800 border-transparent dark:bg-blue-950 dark:text-blue-200' },
    Sending: { label: '發送中', className: 'bg-amber-100 text-amber-800 border-transparent dark:bg-amber-950 dark:text-amber-200' },
    Sent: { label: '已發送', className: 'bg-green-100 text-green-800 border-transparent dark:bg-green-950 dark:text-green-200' },
    Failed: { label: '發送失敗', className: 'bg-red-100 text-red-800 border-transparent dark:bg-red-950 dark:text-red-200' },
};

/** 已發送但有一部分沒送出去，也要看得出來 */
export default function BroadcastStatusBadge({ broadcast }: { broadcast: Pick<Broadcast, 'status' | 'failedCount'> }) {
    const s = STYLES[broadcast.status];
    const partial = broadcast.status === 'Sent' && broadcast.failedCount > 0;
    return (
        <Badge variant="outline" className={partial ? STYLES.Sending.className : s.className}>
            {partial ? '部分送出' : s.label}
        </Badge>
    );
}
