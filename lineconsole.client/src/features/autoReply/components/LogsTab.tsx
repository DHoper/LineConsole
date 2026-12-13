import { Avatar, Card, Empty, Flex, Select, Spin, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { UserRound } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import ResponsiveTable from '@/components/ResponsiveTable';
import { formatDateTime } from '@/features/friends/utils/format';

import { type AutoReplyKind, type AutoReplyLog, type AutoReplyStatus, useAutoReplyLogs } from '../api/autoReplyAPI';

const KIND_TEXT: Record<AutoReplyKind, string> = {
    Welcome: '歡迎訊息',
    Keyword: '關鍵字',
    Ai: 'AI',
    Away: '休息時間',
    AiTest: '試問 AI',
};

const STATUS: Record<AutoReplyStatus, { label: string; color: string }> = {
    Pending: { label: '排隊中', color: 'processing' },
    Running: { label: 'AI 思考中', color: 'processing' },
    Sent: { label: '已回覆', color: 'green' },
    Failed: { label: '失敗', color: 'red' },
    Skipped: { label: '沒有回', color: 'default' },
};

const ALL = 'all';

/** 回覆紀錄：自動回了誰、回了什麼，失敗或沒回的原因（只留最近的） */
export default function LogsTab({ accountId, handoffTagId }: { accountId: string; handoffTagId: string | null }) {
    const [kind, setKind] = useState<AutoReplyKind | null>(null);
    const [page, setPage] = useState(1);
    const { data, isLoading, isFetching } = useAutoReplyLogs(accountId, kind, page);
    const totalPages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

    const columns: ColumnsType<AutoReplyLog> = [
        {
            key: 'time',
            title: '時間',
            width: 150,
            render: (_, l) => <span className="whitespace-nowrap text-sm text-gray-500">{formatDateTime(l.createdAt)}</span>,
        },
        { key: 'friend', title: '客人', width: 180, render: (_, l) => <Friend log={l} /> },
        { key: 'talk', title: '對話', render: (_, l) => <Talk log={l} /> },
        { key: 'status', title: '狀態', width: 130, render: (_, l) => <Status log={l} handoffTagId={handoffTagId} /> },
    ];

    return (
        <Card
            title={
                <span className="inline-flex items-center gap-2">
                    回覆紀錄
                    {isFetching && !isLoading && <Spin size="small" />}
                </span>
            }
            extra={
                <Select
                    aria-label="篩選種類"
                    className="w-32"
                    value={kind ?? ALL}
                    onChange={(v: string) => {
                        setKind(v === ALL ? null : (v as AutoReplyKind));
                        setPage(1);
                    }}
                    options={[{ value: ALL, label: '全部' }, ...(Object.keys(KIND_TEXT) as AutoReplyKind[]).map((k) => ({ value: k, label: KIND_TEXT[k] }))]}
                />
            }
        >
            <p className="mb-4 text-sm text-gray-500">自動回覆了誰、回了什麼。轉給店員的會標出來，記得回覆客人。</p>
            <ResponsiveTable<AutoReplyLog>
                rowKey="id"
                loading={isLoading}
                columns={columns}
                dataSource={data?.items ?? []}
                locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={isLoading ? '載入中...' : '還沒有自動回覆的紀錄。'} /> }}
                pagination={
                    data && totalPages > 1
                        ? { current: page, pageSize: data.pageSize, total: data.total, onChange: setPage, showSizeChanger: false }
                        : false
                }
                mobileCard={(l) => (
                    <Card size="small">
                        <Flex justify="space-between" align="start" gap={8} className="mb-2">
                            <Friend log={l} />
                            <Status log={l} handoffTagId={handoffTagId} />
                        </Flex>
                        <Talk log={l} />
                        <p className="m-0 mt-2 text-xs text-gray-400">{formatDateTime(l.createdAt)}</p>
                    </Card>
                )}
            />
        </Card>
    );
}

function Friend({ log: l }: { log: AutoReplyLog }) {
    if (l.kind === 'AiTest') return <span className="text-sm text-gray-500">（後台試問）</span>;
    return (
        <div className="flex min-w-0 items-center gap-2">
            <Avatar size={28} src={l.friendPictureUrl || undefined} className="shrink-0">
                {(l.friendName ?? '?').slice(0, 1)}
            </Avatar>
            <span className="truncate text-sm">{l.friendName ?? '（沒有名字）'}</span>
        </div>
    );
}

function Talk({ log: l }: { log: AutoReplyLog }) {
    return (
        <div className="space-y-1 text-sm">
            <div className="flex flex-wrap items-center gap-1.5">
                <Tag className="m-0">
                    {KIND_TEXT[l.kind]}
                    {l.ruleName && `・${l.ruleName}`}
                </Tag>
                {l.handoff && (
                    <Tag color="orange" className="m-0" icon={<UserRound size={12} className="mr-1 inline" />}>
                        轉給店員
                    </Tag>
                )}
            </div>
            {l.incomingText && <p className="m-0 text-gray-500 break-words">客人：{l.incomingText}</p>}
            {l.replyText && <p className="m-0 whitespace-pre-wrap break-words line-clamp-4">回覆：{l.replyText}</p>}
            {l.error && <p className="m-0 text-xs text-red-600 break-words">{l.error}</p>}
        </div>
    );
}

function Status({ log: l, handoffTagId }: { log: AutoReplyLog; handoffTagId: string | null }) {
    const s = STATUS[l.status];
    return (
        <div className="shrink-0 text-right md:text-left">
            <Tag color={s.color} className="m-0">
                {s.label}
            </Tag>
            {l.friendId && l.handoff && handoffTagId && (
                <Link to={`/friends?tag=${handoffTagId}`} className="mt-1 block text-xs underline underline-offset-2">
                    看等待回覆的客人
                </Link>
            )}
        </div>
    );
}
