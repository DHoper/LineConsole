import { Loader2, UserRound } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { formatDateTime } from '@/features/friends/utils/format';

import { type AutoReplyKind, type AutoReplyLog, type AutoReplyStatus, useAutoReplyLogs } from '../api/autoReplyAPI';

const KIND_TEXT: Record<AutoReplyKind, string> = {
    Welcome: '歡迎訊息',
    Keyword: '關鍵字',
    Ai: 'AI',
    Away: '休息時間',
    AiTest: '試問 AI',
};

const STATUS: Record<AutoReplyStatus, { label: string; className: string }> = {
    Pending: { label: '排隊中', className: 'bg-blue-100 text-blue-800 border-transparent dark:bg-blue-950 dark:text-blue-200' },
    Running: { label: 'AI 思考中', className: 'bg-blue-100 text-blue-800 border-transparent dark:bg-blue-950 dark:text-blue-200' },
    Sent: { label: '已回覆', className: 'bg-green-100 text-green-800 border-transparent dark:bg-green-950 dark:text-green-200' },
    Failed: { label: '失敗', className: 'bg-red-100 text-red-800 border-transparent dark:bg-red-950 dark:text-red-200' },
    Skipped: { label: '沒有回', className: 'bg-muted text-muted-foreground border-transparent' },
};

const ALL = 'all';

/** 回覆紀錄：自動回了誰、回了什麼，失敗或沒回的原因（只留最近的） */
export default function LogsTab({ accountId, handoffTagId }: { accountId: string; handoffTagId: string | null }) {
    const [kind, setKind] = useState<AutoReplyKind | null>(null);
    const [page, setPage] = useState(1);
    const { data, isLoading, isFetching } = useAutoReplyLogs(accountId, kind, page);
    const totalPages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

    return (
        <Card>
            <CardHeader className="flex flex-row flex-wrap items-start justify-between gap-4">
                <div className="space-y-1.5">
                    <CardTitle className="text-base flex items-center gap-2">
                        回覆紀錄
                        {isFetching && !isLoading && <Loader2 className="h-4 w-4 animate-spin text-muted-foreground" />}
                    </CardTitle>
                    <CardDescription>自動回覆了誰、回了什麼。轉給店員的會標出來，記得回覆客人。</CardDescription>
                </div>
                <Select
                    value={kind ?? ALL}
                    onValueChange={(v) => {
                        setKind(v === ALL ? null : (v as AutoReplyKind));
                        setPage(1);
                    }}
                >
                    <SelectTrigger className="w-36" aria-label="篩選種類">
                        <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                        <SelectItem value={ALL}>全部</SelectItem>
                        {(Object.keys(KIND_TEXT) as AutoReplyKind[]).map((k) => (
                            <SelectItem key={k} value={k}>
                                {KIND_TEXT[k]}
                            </SelectItem>
                        ))}
                    </SelectContent>
                </Select>
            </CardHeader>
            <CardContent>
                {isLoading ? (
                    <p className="text-sm text-muted-foreground">載入中...</p>
                ) : !data || data.items.length === 0 ? (
                    <p className="py-8 text-center text-sm text-muted-foreground">還沒有自動回覆的紀錄。</p>
                ) : (
                    <>
                        <Table>
                            <TableHeader>
                                <TableRow>
                                    <TableHead className="w-36">時間</TableHead>
                                    <TableHead className="w-40">客人</TableHead>
                                    <TableHead>對話</TableHead>
                                    <TableHead className="w-28">狀態</TableHead>
                                </TableRow>
                            </TableHeader>
                            <TableBody>
                                {data.items.map((l) => (
                                    <LogRow key={l.id} log={l} handoffTagId={handoffTagId} />
                                ))}
                            </TableBody>
                        </Table>
                        {totalPages > 1 && (
                            <div className="flex items-center justify-end gap-2 pt-4">
                                <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>
                                    上一頁
                                </Button>
                                <span className="text-sm text-muted-foreground tabular-nums">
                                    {page} / {totalPages}
                                </span>
                                <Button variant="outline" size="sm" disabled={page >= totalPages} onClick={() => setPage(page + 1)}>
                                    下一頁
                                </Button>
                            </div>
                        )}
                    </>
                )}
            </CardContent>
        </Card>
    );
}

function LogRow({ log: l, handoffTagId }: { log: AutoReplyLog; handoffTagId: string | null }) {
    const s = STATUS[l.status];
    return (
        <TableRow>
            <TableCell className="text-sm text-muted-foreground whitespace-nowrap align-top">{formatDateTime(l.createdAt)}</TableCell>
            <TableCell className="align-top">
                {l.kind === 'AiTest' ? (
                    <span className="text-sm text-muted-foreground">（後台試問）</span>
                ) : (
                    <div className="flex items-center gap-2 min-w-0">
                        <Avatar className="h-7 w-7">
                            {l.friendPictureUrl && <AvatarImage src={l.friendPictureUrl} alt="" />}
                            <AvatarFallback className="text-xs">{(l.friendName ?? '?').slice(0, 1)}</AvatarFallback>
                        </Avatar>
                        <span className="truncate text-sm">{l.friendName ?? '（沒有名字）'}</span>
                    </div>
                )}
            </TableCell>
            <TableCell className="align-top">
                <div className="space-y-1 text-sm">
                    <div className="flex flex-wrap items-center gap-1.5">
                        <Badge variant="outline" className="font-normal">
                            {KIND_TEXT[l.kind]}
                            {l.ruleName && `・${l.ruleName}`}
                        </Badge>
                        {l.handoff && (
                            <Badge variant="secondary" className="gap-1 font-normal">
                                <UserRound className="h-3 w-3" />
                                轉給店員
                            </Badge>
                        )}
                    </div>
                    {l.incomingText && <p className="text-muted-foreground break-words">客人：{l.incomingText}</p>}
                    {l.replyText && <p className="whitespace-pre-wrap break-words line-clamp-4">回覆：{l.replyText}</p>}
                    {l.error && <p className="text-xs text-destructive break-words">{l.error}</p>}
                </div>
            </TableCell>
            <TableCell className="align-top">
                <Badge variant="outline" className={s.className}>
                    {s.label}
                </Badge>
                {l.friendId && l.handoff && handoffTagId && (
                    <Link to={`/friends?tag=${handoffTagId}`} className="block text-xs underline underline-offset-2 mt-1 text-muted-foreground">
                        看等待回覆的客人
                    </Link>
                )}
            </TableCell>
        </TableRow>
    );
}
