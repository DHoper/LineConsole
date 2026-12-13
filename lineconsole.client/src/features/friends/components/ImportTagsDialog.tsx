import { Alert, Button, Flex, Modal, Typography, Upload } from 'antd';
import { FileUp } from 'lucide-react';
import { useState } from 'react';

import { type TagImportResult, tagsAPI, useImportTagCsv } from '@/features/tags/api/tagsAPI';
import { toast } from '@/libs/ui/toast';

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
        <Modal open title="用 CSV 匯入標籤" onCancel={onClose} footer={null} width={{ xs: '100%', md: 600 }}>
            <div className="flex flex-col gap-4">
                <Typography.Paragraph type="secondary" className="!mb-0">
                    只會替好友加上標籤，不會拿掉原本的。檔案裡沒看過的標籤名稱會自動新增。
                </Typography.Paragraph>

                {result ? (
                    <ImportResult result={result} onClose={onClose} />
                ) : (
                    <form onSubmit={submit} className="space-y-4">
                        <Alert
                            type="info"
                            showIcon
                            title="檔案格式"
                            description={
                                <div className="space-y-2 text-sm">
                                    <p>
                                        第一欄是 LINE userId（U 開頭、33 個字），第二欄是標籤，多個標籤用「;」或「、」隔開。
                                        第一列可以是標題（要有「LINE userId」和「標籤」兩欄）。
                                    </p>
                                    <pre className="overflow-x-auto rounded bg-white px-2 py-1 font-mono text-xs">{'LINE userId,標籤\nU0123456789abcdef0123456789abcdef,VIP;常客'}</pre>
                                    <p>
                                        最簡單的做法：先
                                        <a href={tagsAPI.exportUrl(accountId)} download className="mx-1 underline underline-offset-2">
                                            匯出目前的好友
                                        </a>
                                        ，用 Excel 在「標籤」欄填好再匯入。Excel 存成 CSV（UTF-8 或 Big5 都可以）。
                                    </p>
                                </div>
                            }
                        />
                        <Upload.Dragger
                            accept=".csv,.txt,text/csv"
                            aria-label="CSV 檔案"
                            maxCount={1}
                            multiple={false}
                            fileList={file ? [{ uid: 'csv', name: file.name, status: 'done', size: file.size }] : []}
                            beforeUpload={(f) => {
                                setFile(f);
                                return false;
                            }}
                            onRemove={() => setFile(null)}
                        >
                            <div className="flex flex-col items-center gap-1 py-2">
                                <FileUp size={28} className="text-[#05A046]" />
                                <span>點這裡選檔案，或把 CSV 檔拖進來</span>
                                <span className="text-xs text-muted-foreground">最多 5 MB</span>
                            </div>
                        </Upload.Dragger>
                        <Flex justify="flex-end" gap={8}>
                            <Button onClick={onClose}>
                                取消
                            </Button>
                            <Button type="primary" htmlType="submit" disabled={!file || importCsv.isPending} loading={importCsv.isPending}>
                                {importCsv.isPending ? '匯入中...' : '匯入'}
                            </Button>
                        </Flex>
                    </form>
                )}
            </div>
        </Modal>
    );
}

function ImportResult({ result, onClose }: { result: TagImportResult; onClose: () => void }) {
    const problems = result.unknownUsers > 0 || result.errors.length > 0;
    return (
        <div className="space-y-4 text-sm" aria-live="polite">
            <Alert
                type="success"
                showIcon
                title={`讀了 ${formatNumber(result.rows)} 列，對到 ${formatNumber(result.matchedFriends)} 位好友，新貼上 ${formatNumber(result.tagsAdded)} 個標籤。`}
                description={result.createdTags.length > 0 ? `新增的標籤：${result.createdTags.join('、')}` : undefined}
            />
            {problems && (
                <Alert
                    type="warning"
                    showIcon
                    title="有些資料沒有匯入"
                    description={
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
                    }
                />
            )}
            <Flex justify="flex-end">
                <Button type="primary" onClick={onClose}>
                    完成
                </Button>
            </Flex>
        </div>
    );
}
