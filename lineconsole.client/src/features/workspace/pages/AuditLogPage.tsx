import { Alert, Button, Card, Empty, Flex, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ChevronLeft, ChevronRight, ShieldCheck } from 'lucide-react';
import { useState } from 'react';

import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { useAuth } from '@/features/auth/stores/useAuth';

import { type AuditLog, useAuditLogs } from '../api/workspaceAPI';

const timeFormat = new Intl.DateTimeFormat('zh-TW', { dateStyle: 'short', timeStyle: 'short' });

const columns: ColumnsType<AuditLog> = [
    {
        title: '時間',
        key: 'createdAt',
        width: 170,
        render: (_, l) => <Typography.Text type="secondary" className="whitespace-nowrap">{timeFormat.format(new Date(l.createdAt))}</Typography.Text>,
    },
    { title: '操作', dataIndex: 'actionName', key: 'actionName', width: 150, render: (v: string) => <span className="font-medium">{v}</span> },
    {
        title: '對象',
        key: 'target',
        render: (_, l) => (
            <span className="break-words">
                {l.target}
                {l.detail && <Typography.Text type="secondary" className="ml-1">（{l.detail}）</Typography.Text>}
            </span>
        ),
    },
    { title: '操作的人', key: 'actor', width: 220, render: (_, l) => <span className="break-all">{l.actorEmail ?? '系統'}</span> },
    {
        title: 'IP',
        key: 'ip',
        width: 128,
        render: (_, l) => (
            <Typography.Text type="secondary" className="font-mono text-xs">
                {l.ipAddress ?? '-'}
            </Typography.Text>
        ),
    },
];

/** 操作紀錄：誰、什麼時候、從哪個 IP、做了什麼（管理員以上看得到） */
export default function AuditLogPage() {
    const { can } = useAuth();
    const [page, setPage] = useState(1);
    const allowed = can('Admin');
    const { data, isLoading } = useAuditLogs(page, allowed);
    const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

    return (
        <Page title="操作紀錄" description="店家裡重要的操作都會記下來：綁定帳號、邀請或移除成員、改角色…" width="wide">
            {!allowed ? (
                <Alert type="info" showIcon icon={<ShieldCheck size={18} />} title="操作紀錄只有管理員以上看得到。" />
            ) : (
                <Card
                    title="最近的操作"
                    extra={data && <Typography.Text type="secondary" className="text-xs">共 {data.total} 筆</Typography.Text>}
                    styles={{ body: { padding: 0 } }}
                >
                    <div className="p-3 md:p-0">
                        <ResponsiveTable<AuditLog>
                            rowKey="id"
                            columns={columns}
                            dataSource={data?.items ?? []}
                            loading={isLoading}
                            pagination={false}
                            tableLayout="fixed"
                            scroll={{ x: 960 }}
                            locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="還沒有紀錄" /> }}
                            mobileCard={(l) => (
                                <Card size="small">
                                    <Flex justify="space-between" align="start" gap={8}>
                                        <span className="font-medium">{l.actionName}</span>
                                        <Typography.Text type="secondary" className="text-xs shrink-0">
                                            {timeFormat.format(new Date(l.createdAt))}
                                        </Typography.Text>
                                    </Flex>
                                    {(l.target || l.detail) && (
                                        <div className="mt-1 text-sm break-words">
                                            {l.target}
                                            {l.detail && <Typography.Text type="secondary" className="ml-1">（{l.detail}）</Typography.Text>}
                                        </div>
                                    )}
                                    <Typography.Text type="secondary" className="mt-2 block text-xs break-all">
                                        {l.actorEmail ?? '系統'}・IP {l.ipAddress ?? '-'}
                                    </Typography.Text>
                                </Card>
                            )}
                        />
                    </div>
                    {pages > 1 && (
                        <Flex justify="end" align="center" gap={8} className="border-t border-gray-100 px-4 py-3 text-sm">
                            <Button size="small" icon={<ChevronLeft size={16} />} disabled={page <= 1} onClick={() => setPage((p) => p - 1)} aria-label="上一頁" />
                            <span>
                                {page} / {pages}
                            </span>
                            <Button size="small" icon={<ChevronRight size={16} />} disabled={page >= pages} onClick={() => setPage((p) => p + 1)} aria-label="下一頁" />
                        </Flex>
                    )}
                </Card>
            )}
        </Page>
    );
}
