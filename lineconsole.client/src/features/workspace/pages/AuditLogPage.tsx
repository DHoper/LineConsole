import { ChevronLeft, ChevronRight } from 'lucide-react';
import { useState } from 'react';

import { Button } from '@/components/ui/button';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { useAuth } from '@/features/auth/stores/useAuth';

import { useAuditLogs } from '../api/workspaceAPI';

const timeFormat = new Intl.DateTimeFormat('zh-TW', { dateStyle: 'short', timeStyle: 'short' });

/** 操作紀錄：誰、什麼時候、從哪個 IP、做了什麼（管理員以上看得到） */
export default function AuditLogPage() {
    const { can } = useAuth();
    const [page, setPage] = useState(1);
    const allowed = can('Admin');
    const { data, isLoading } = useAuditLogs(page, allowed);
    const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

    return (
        <div className="p-6 space-y-6 max-w-5xl mx-auto">
            <div>
                <h1 className="text-2xl font-bold">操作紀錄</h1>
                <p className="text-sm text-muted-foreground mt-1">店家裡重要的操作都會記下來：綁定帳號、邀請或移除成員、改角色…</p>
            </div>

            {!allowed ? (
                <p className="rounded-lg border bg-white p-6 text-sm text-muted-foreground">操作紀錄只有管理員以上看得到。</p>
            ) : (
                <>
                    <div className="rounded-lg border bg-white">
                        <Table>
                            <TableHeader>
                                <TableRow>
                                    <TableHead className="w-40">時間</TableHead>
                                    <TableHead>操作</TableHead>
                                    <TableHead>對象</TableHead>
                                    <TableHead>操作的人</TableHead>
                                    <TableHead className="w-32">IP</TableHead>
                                </TableRow>
                            </TableHeader>
                            <TableBody>
                                {isLoading && (
                                    <TableRow>
                                        <TableCell colSpan={5} className="text-muted-foreground">載入中...</TableCell>
                                    </TableRow>
                                )}
                                {data?.items.length === 0 && (
                                    <TableRow>
                                        <TableCell colSpan={5} className="text-muted-foreground">還沒有紀錄</TableCell>
                                    </TableRow>
                                )}
                                {data?.items.map((l) => (
                                    <TableRow key={l.id}>
                                        <TableCell className="text-sm text-muted-foreground">{timeFormat.format(new Date(l.createdAt))}</TableCell>
                                        <TableCell className="font-medium">{l.actionName}</TableCell>
                                        <TableCell className="text-sm">
                                            {l.target}
                                            {l.detail && <span className="ml-1 text-muted-foreground">（{l.detail}）</span>}
                                        </TableCell>
                                        <TableCell className="text-sm">{l.actorEmail ?? '系統'}</TableCell>
                                        <TableCell className="text-xs font-mono text-muted-foreground">{l.ipAddress ?? '-'}</TableCell>
                                    </TableRow>
                                ))}
                            </TableBody>
                        </Table>
                    </div>
                    {pages > 1 && (
                        <div className="flex items-center justify-end gap-2 text-sm">
                            <Button size="sm" variant="outline" disabled={page <= 1} onClick={() => setPage((p) => p - 1)} aria-label="上一頁">
                                <ChevronLeft className="w-4 h-4" />
                            </Button>
                            <span>
                                {page} / {pages}
                            </span>
                            <Button size="sm" variant="outline" disabled={page >= pages} onClick={() => setPage((p) => p + 1)} aria-label="下一頁">
                                <ChevronRight className="w-4 h-4" />
                            </Button>
                        </div>
                    )}
                </>
            )}
        </div>
    );
}
