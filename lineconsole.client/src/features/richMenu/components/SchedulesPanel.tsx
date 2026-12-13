import { Button, Card, Empty, Popconfirm, Tag, Tooltip, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { CalendarClock } from 'lucide-react';

import ResponsiveTable from '@/components/ResponsiveTable';
import { toast } from '@/libs/ui/toast';

import { useCancelSchedule } from '../api/useRichMenuMutation';
import type { RichMenuSchedule } from '../types';
import { formatTime, STATUS_LABEL } from '../utils/schedule';

const STATUS_COLOR: Record<RichMenuSchedule['status'], string> = {
    Pending: 'processing',
    Active: 'green',
    Completed: 'default',
    Cancelled: 'default',
    Failed: 'red',
    Skipped: 'orange',
};

/** 排程清單：背景服務會改變狀態，所以每 10 秒重抓一次 */
export default function SchedulesPanel({ accountId, schedules }: { accountId: string; schedules: RichMenuSchedule[] }) {
    const cancel = useCancelSchedule(accountId);

    const statusOf = (s: RichMenuSchedule) => (
        <div>
            <Tooltip title={s.lastError ?? undefined}>
                <Tag color={STATUS_COLOR[s.status]}>{STATUS_LABEL[s.status]}</Tag>
            </Tooltip>
            {s.lastError && (
                <Typography.Text type="secondary" className="block text-xs mt-1">
                    {s.lastError}
                </Typography.Text>
            )}
        </div>
    );

    const cancelButton = (s: RichMenuSchedule) =>
        s.status === 'Pending' ? (
            <Popconfirm
                title="取消這個排程？"
                description="取消後時間到也不會切換選單。"
                okText="取消排程"
                cancelText="保留"
                okButtonProps={{ danger: true }}
                onConfirm={() => cancel.mutate(s.id, { onSuccess: () => toast.success('排程已取消') })}
            >
                <Button size="small" type="text" danger disabled={cancel.isPending}>
                    取消
                </Button>
            </Popconfirm>
        ) : null;

    const timeOf = (s: RichMenuSchedule) => (
        <span className="tabular-nums">
            {formatTime(s.startTime)} ～ {formatTime(s.endTime)}
        </span>
    );

    const columns: ColumnsType<RichMenuSchedule> = [
        { title: '選單', dataIndex: 'richMenuName', key: 'name' },
        { title: '時段', key: 'time', render: (_, s) => timeOf(s) },
        { title: '狀態', key: 'status', render: (_, s) => statusOf(s) },
        { title: '', key: 'actions', align: 'right', render: (_, s) => cancelButton(s) },
    ];

    return (
        <Card
            title={
                <span className="flex items-center gap-2">
                    <CalendarClock size={18} />
                    排程
                </span>
            }
        >
            {schedules.length === 0 ? (
                <Empty
                    image={Empty.PRESENTED_IMAGE_SIMPLE}
                    description="還沒有排程。在選單卡片的「⋮」選「設定排程」，可以讓選單在指定時段自動上線、結束後自動還原。"
                />
            ) : (
                <ResponsiveTable<RichMenuSchedule>
                    rowKey="id"
                    columns={columns}
                    dataSource={schedules}
                    pagination={false}
                    size="middle"
                    mobileCard={(s) => (
                        <Card size="small" role="row">
                            <div className="flex items-start justify-between gap-2">
                                <div className="min-w-0 space-y-1">
                                    <div className="font-medium break-words">{s.richMenuName}</div>
                                    <div className="text-sm text-gray-500">{timeOf(s)}</div>
                                </div>
                                {cancelButton(s)}
                            </div>
                            <div className="mt-2">{statusOf(s)}</div>
                        </Card>
                    )}
                />
            )}
        </Card>
    );
}
