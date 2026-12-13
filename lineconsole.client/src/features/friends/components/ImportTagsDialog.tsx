import { CircleAlert, CircleCheck } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { type TagImportResult, tagsAPI, useImportTagCsv } from '@/features/tags/api/tagsAPI';

import { formatNumber } from '../utils/format';

const MAX_BYTES = 5 * 1024 * 1024;

/**
 * 用 CSV 一次替很多好友貼標籤（例如從 POS、舊會員名單整理出來的 VIP）。
 * 只會「加上」標籤，不會拿掉；沒看過的標籤名稱會自動新增。
 */
export default function ImportTagsDialog({ accountId, onClose }: { accountId: string; onClose: () => void }) {
    const [file, setFile] = useState<File | null>(null);
    const [result, setResult] = useState<TagImportResult | null>(null);
    const importCsv = useImportTagCsv(accountId);

    const submit = (e: React.FormEvent) => {
        e.preventDefault();
        if (!file) {
            toast.warning('請選擇檔案');
            return;
        }
        if (file.size > MAX_BYTES) {
            toast.warning('檔案太大，最多 5 MB');
            return;
        }
        importCsv.mutate(file, { onSuccess: (res) => res.data && setResult(res.data) });
    };

    return (
        <Dialog open onOpenChange={(o) => !o && onClose()}>
            <DialogContent className="max-w-lg">
                <DialogHeader>
                    <DialogTitle>用 CSV 匯入標籤</DialogTitle>
                    <DialogDescription>只會替好友加上標籤，不會拿掉原本的。檔案裡沒看過的標籤名稱會自動新增。</DialogDescription>
                </DialogHeader>

                {result ? (
                    <ImportResult result={result} onClose={onClose} />
                ) : (
                    <form onSubmit={submit} className="space-y-4">
                        <div className="rounded-md bg-muted/50 p-3 text-sm space-y-1.5">
                            <p className="font-medium">檔案格式</p>
                            <p className="text-muted-foreground">
                                第一欄是 LINE userId（U 開頭、33 個字），第二欄是標籤，多個標籤用「;」或「、」隔開。
                                第一列可以是標題（要有「LINE userId」和「標籤」兩欄）。
                            </p>
                            <pre className="overflow-x-auto rounded bg-background px-2 py-1 font-mono text-xs">{'LINE userId,標籤\nU0123456789abcdef0123456789abcdef,VIP;常客'}</pre>
                            <p className="text-muted-foreground">
                                最簡單的做法：先
                                <a href={tagsAPI.exportUrl(accountId)} download className="mx-1 underline underline-offset-2">
                                    匯出目前的好友
                                </a>
                                ，用 Excel 在「標籤」欄填好再匯入。Excel 存成 CSV（UTF-8 或 Big5 都可以）。
                            </p>
                        </div>
                        <Input type="file" accept=".csv,.txt,text/csv" onChange={(e) => setFile(e.target.files?.[0] ?? null)} aria-label="CSV 檔案" />
                        <div className="flex justify-end gap-2">
                            <Button type="button" variant="outline" onClick={onClose}>
                                取消
                            </Button>
                            <Button type="submit" disabled={!file || importCsv.isPending}>
                                {importCsv.isPending ? '匯入中...' : '匯入'}
                            </Button>
                        </div>
                    </form>
                )}
            </DialogContent>
        </Dialog>
    );
}

function ImportResult({ result, onClose }: { result: TagImportResult; onClose: () => void }) {
    const problems = result.unknownUsers > 0 || result.errors.length > 0;
    return (
        <div className="space-y-4 text-sm" aria-live="polite">
            <div className="flex items-start gap-2">
                <CircleCheck className="mt-0.5 h-4 w-4 shrink-0 text-emerald-600 dark:text-emerald-400" />
                <div>
                    讀了 {formatNumber(result.rows)} 列，對到 {formatNumber(result.matchedFriends)} 位好友，新貼上 {formatNumber(result.tagsAdded)} 個標籤。
                    {result.createdTags.length > 0 && <div className="text-muted-foreground">新增的標籤：{result.createdTags.join('、')}</div>}
                </div>
            </div>
            {problems && (
                <div className="flex items-start gap-2">
                    <CircleAlert className="mt-0.5 h-4 w-4 shrink-0 text-amber-600 dark:text-amber-400" />
                    <div className="min-w-0 space-y-1">
                        {result.unknownUsers > 0 && (
                            <div>
                                {formatNumber(result.unknownUsers)} 個 userId 不是這個官方帳號的好友，已略過
                                {result.unknownUserSamples.length > 0 && (
                                    <div className="truncate font-mono text-xs text-muted-foreground">{result.unknownUserSamples.join(', ')}</div>
                                )}
                            </div>
                        )}
                        {result.errors.length > 0 && (
                            <ul className="list-disc pl-4 text-muted-foreground">
                                {result.errors.map((e) => (
                                    <li key={e}>{e}</li>
                                ))}
                            </ul>
                        )}
                    </div>
                </div>
            )}
            <div className="flex justify-end">
                <Button onClick={onClose}>完成</Button>
            </div>
        </div>
    );
}
