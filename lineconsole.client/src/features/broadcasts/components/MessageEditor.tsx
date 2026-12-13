import { Button, Card, Flex, Form, Input, Select, Space, Tooltip, Typography } from 'antd';
import { ArrowDown, ArrowUp, ImagePlus, Plus, Trash2, X } from 'lucide-react';
import { useId, useRef, useState } from 'react';

import { toast } from '@/libs/ui/toast';

import { type ButtonAction, imageSrc, LIMITS, type MessageButton, type MessageItem, useBroadcastActions } from '../api/broadcastsAPI';
import { prepareImage } from './prepareImage';

const KIND_LABEL = { text: '文字', image: '圖片', buttons: '按鈕卡片' } as const;

const ACTIONS: { value: ButtonAction; label: string; placeholder: string; hint: string }[] = [
    { value: 'uri', label: '打開網址', placeholder: 'https://', hint: '好友點了會打開這個網址' },
    { value: 'message', label: '替好友傳一句話', placeholder: '例如：我要訂位', hint: '好友點了，聊天室會出現好友傳出這句話（可以觸發關鍵字自動貼標）' },
    { value: 'postback', label: '觸發自動貼標', placeholder: '例如：invite-friend', hint: '填「標籤」頁裡「點了圖文選單或按鈕」規則的資料，好友點了就自動貼標' },
];

interface MessageEditorProps {
    accountId: string;
    index: number;
    total: number;
    value: MessageItem;
    onChange: (value: MessageItem) => void;
    onMove: (delta: -1 | 1) => void;
    onRemove: () => void;
}

/** 一則訊息的編輯框：文字／圖片／按鈕卡片 */
export default function MessageEditor({ accountId, index, total, value, onChange, onMove, onRemove }: MessageEditorProps) {
    const set = (patch: Partial<MessageItem>) => onChange({ ...value, ...patch });

    return (
        <Card
            size="small"
            title={
                <span className="text-sm font-medium">
                    第 {index + 1} 則・{KIND_LABEL[value.type]}
                </span>
            }
            extra={
                <Space size={2}>
                    <Tooltip title="往上移">
                        <Button type="text" size="small" aria-label="往上移" disabled={index === 0} icon={<ArrowUp size={16} />} onClick={() => onMove(-1)} />
                    </Tooltip>
                    <Tooltip title="往下移">
                        <Button
                            type="text"
                            size="small"
                            aria-label="往下移"
                            disabled={index === total - 1}
                            icon={<ArrowDown size={16} />}
                            onClick={() => onMove(1)}
                        />
                    </Tooltip>
                    <Tooltip title="刪除這則">
                        <Button type="text" size="small" danger aria-label={`刪除第 ${index + 1} 則`} icon={<Trash2 size={16} />} onClick={onRemove} />
                    </Tooltip>
                </Space>
            }
        >
            {value.type === 'text' && (
                <Input.TextArea
                    aria-label={`第 ${index + 1} 則文字`}
                    autoSize={{ minRows: 4, maxRows: 12 }}
                    maxLength={LIMITS.text}
                    showCount
                    style={{ marginBottom: 20 }}
                    placeholder="想對好友說什麼？網址直接貼進來就好"
                    value={value.text ?? ''}
                    onChange={(e) => set({ text: e.target.value })}
                />
            )}

            {value.type === 'image' && (
                <ImageField accountId={accountId} imageId={value.imageId ?? null} maxWidth={2048} onChange={(imageId) => set({ imageId })} />
            )}

            {value.type === 'buttons' && <CardFields accountId={accountId} value={value} set={set} />}
        </Card>
    );
}

function CardFields({ accountId, value, set }: { accountId: string; value: MessageItem; set: (patch: Partial<MessageItem>) => void }) {
    const id = useId();
    const hasHeader = !!value.title?.trim() || !!value.imageId;
    const maxText = hasHeader ? LIMITS.cardTextWithHeader : LIMITS.cardText;
    const textLength = (value.text ?? '').length;
    const updateButton = (j: number, patch: Partial<MessageButton>) =>
        set({ buttons: value.buttons.map((b, k) => (k === j ? { ...b, ...patch } : b)) });

    return (
        <Form layout="vertical" component="div" className="[&_.ant-form-item]:mb-4 [&_.ant-form-item:last-child]:mb-0">
            <Form.Item label="卡片圖片（可以不放）">
                <ImageField accountId={accountId} imageId={value.imageId ?? null} maxWidth={1024} optional onChange={(imageId) => set({ imageId })} />
            </Form.Item>
            <Form.Item label="標題（可以不放）" htmlFor={`${id}-title`}>
                <Input
                    id={`${id}-title`}
                    maxLength={LIMITS.title}
                    showCount
                    placeholder="例如：會員專屬優惠"
                    value={value.title ?? ''}
                    onChange={(e) => set({ title: e.target.value })}
                />
            </Form.Item>
            <Form.Item
                label="說明"
                htmlFor={`${id}-text`}
                validateStatus={textLength > maxText ? 'error' : undefined}
                help={
                    <span className="flex justify-between gap-2">
                        <span>{hasHeader ? '有圖或標題時最多 60 字' : ''}</span>
                        <span className="tabular-nums">
                            {textLength} / {maxText}
                        </span>
                    </span>
                }
            >
                <Input.TextArea
                    id={`${id}-text`}
                    autoSize={{ minRows: 3, maxRows: 8 }}
                    placeholder="簡單說明，例如：點下面的按鈕領取"
                    value={value.text ?? ''}
                    onChange={(e) => set({ text: e.target.value })}
                />
            </Form.Item>
            <Form.Item label={`按鈕（最多 ${LIMITS.buttons} 個）`}>
                <div className="space-y-2">
                    {value.buttons.map((b, j) => {
                        const action = ACTIONS.find((a) => a.value === b.action) ?? ACTIONS[0];
                        return (
                            <div key={j} className="rounded-lg border border-black/10 dark:border-white/15 bg-black/[0.02] dark:bg-white/[0.03] p-3 space-y-2">
                                <Flex gap={8} wrap align="center">
                                    <Input
                                        aria-label={`按鈕 ${j + 1} 文字`}
                                        className="min-w-0 flex-1 basis-40"
                                        maxLength={LIMITS.label}
                                        placeholder="按鈕上的字"
                                        value={b.label}
                                        onChange={(e) => updateButton(j, { label: e.target.value })}
                                    />
                                    <Flex gap={4} className="flex-1 basis-40 sm:flex-none sm:basis-auto">
                                        <Select
                                            aria-label={`按鈕 ${j + 1} 動作`}
                                            className="flex-1 sm:w-44"
                                            value={b.action}
                                            options={ACTIONS.map((a) => ({ value: a.value, label: a.label }))}
                                            onChange={(v) => updateButton(j, { action: v })}
                                        />
                                        <Button
                                            type="text"
                                            aria-label={`刪除按鈕 ${j + 1}`}
                                            icon={<X size={16} />}
                                            onClick={() => set({ buttons: value.buttons.filter((_, k) => k !== j) })}
                                        />
                                    </Flex>
                                </Flex>
                                <Input
                                    aria-label={`按鈕 ${j + 1} 內容`}
                                    maxLength={b.action === 'uri' ? 1000 : LIMITS.value}
                                    placeholder={action.placeholder}
                                    value={b.value}
                                    onChange={(e) => updateButton(j, { value: e.target.value })}
                                />
                                <Typography.Text type="secondary" className="block text-xs">
                                    {action.hint}
                                </Typography.Text>
                            </div>
                        );
                    })}
                    {value.buttons.length < LIMITS.buttons && (
                        <Button
                            size="small"
                            icon={<Plus size={16} />}
                            onClick={() => set({ buttons: [...value.buttons, { label: '', action: 'uri', value: '' }] })}
                        >
                            加一個按鈕
                        </Button>
                    )}
                </div>
            </Form.Item>
        </Form>
    );
}

interface ImageFieldProps {
    accountId: string;
    imageId: string | null;
    /** 按鈕卡片的圖最寬 1024px；圖片訊息 2048px 就很清楚了 */
    maxWidth: number;
    optional?: boolean;
    onChange: (imageId: string | null) => void;
}

/** 選圖 → 瀏覽器先縮小 → 上傳 */
function ImageField({ accountId, imageId, maxWidth, optional, onChange }: ImageFieldProps) {
    const input = useRef<HTMLInputElement>(null);
    const { upload } = useBroadcastActions(accountId);
    const [busy, setBusy] = useState(false);

    const pick = async (file: File | undefined) => {
        if (!file) return;
        setBusy(true);
        try {
            const { blob, name } = await prepareImage(file, maxWidth);
            const res = await upload.mutateAsync({ file: blob, name });
            if (res.data) onChange(res.data.id);
        } catch (e) {
            // 上傳失敗（伺服器回錯誤）已經跳過通知了；這裡只處理縮圖時的錯誤
            if (e instanceof Error && !('isAxiosError' in e)) toast.error(e.message);
        } finally {
            setBusy(false);
            if (input.current) input.current.value = '';
        }
    };

    return (
        <div className="flex flex-wrap items-center gap-3">
            {imageId ? (
                <img
                    src={imageSrc(imageId)}
                    alt="已上傳的圖片"
                    className="h-20 w-28 rounded-lg border border-black/10 object-cover bg-black/5"
                />
            ) : (
                <button
                    type="button"
                    aria-hidden
                    tabIndex={-1}
                    onClick={() => input.current?.click()}
                    className="h-20 w-28 rounded-lg border border-dashed border-black/20 dark:border-white/25 flex items-center justify-center text-black/40 dark:text-white/40 hover:border-[#05A046] hover:text-[#05A046] transition-colors cursor-pointer bg-transparent"
                >
                    <ImagePlus size={24} />
                </button>
            )}
            <div className="min-w-0 flex-1 basis-48 space-y-1.5">
                <Space wrap size={8}>
                    <Button size="small" loading={busy} onClick={() => input.current?.click()}>
                        {imageId ? '換一張' : '上傳圖片'}
                    </Button>
                    {optional && imageId && (
                        <Button size="small" type="text" danger onClick={() => onChange(null)}>
                            移除
                        </Button>
                    )}
                </Space>
                <Typography.Text type="secondary" className="block text-xs">
                    JPG 或 PNG。太大的圖會自動縮小到 1 MB 以內。
                </Typography.Text>
            </div>
            <input ref={input} type="file" accept="image/*" className="hidden" aria-label="選擇圖片" onChange={(e) => pick(e.target.files?.[0])} />
        </div>
    );
}
