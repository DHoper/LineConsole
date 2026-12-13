import { ArrowDown, ArrowUp, ImagePlus, Loader2, Plus, Trash2, X } from 'lucide-react';
import { useId, useRef, useState } from 'react';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Textarea } from '@/components/ui/textarea';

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
        <div className="rounded-lg border bg-card p-4 space-y-3">
            <div className="flex items-center justify-between gap-2">
                <p className="text-sm font-medium">
                    第 {index + 1} 則・{KIND_LABEL[value.type]}
                </p>
                <div className="flex gap-1">
                    <Button variant="ghost" size="icon" className="h-8 w-8" aria-label="往上移" disabled={index === 0} onClick={() => onMove(-1)}>
                        <ArrowUp className="h-4 w-4" />
                    </Button>
                    <Button variant="ghost" size="icon" className="h-8 w-8" aria-label="往下移" disabled={index === total - 1} onClick={() => onMove(1)}>
                        <ArrowDown className="h-4 w-4" />
                    </Button>
                    <Button variant="ghost" size="icon" className="h-8 w-8" aria-label={`刪除第 ${index + 1} 則`} onClick={onRemove}>
                        <Trash2 className="h-4 w-4" />
                    </Button>
                </div>
            </div>

            {value.type === 'text' && (
                <div className="space-y-1">
                    <Textarea
                        aria-label={`第 ${index + 1} 則文字`}
                        rows={5}
                        maxLength={LIMITS.text}
                        placeholder="想對好友說什麼？網址直接貼進來就好"
                        value={value.text ?? ''}
                        onChange={(e) => set({ text: e.target.value })}
                    />
                    <p className="text-xs text-muted-foreground text-right tabular-nums">
                        {(value.text ?? '').length} / {LIMITS.text}
                    </p>
                </div>
            )}

            {value.type === 'image' && (
                <ImageField accountId={accountId} imageId={value.imageId ?? null} maxWidth={2048} onChange={(imageId) => set({ imageId })} />
            )}

            {value.type === 'buttons' && <CardFields accountId={accountId} value={value} set={set} />}
        </div>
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
        <div className="space-y-3">
            <div className="space-y-1.5">
                <Label>卡片圖片（可以不放）</Label>
                <ImageField accountId={accountId} imageId={value.imageId ?? null} maxWidth={1024} optional onChange={(imageId) => set({ imageId })} />
            </div>
            <div className="space-y-1.5">
                <Label htmlFor={`${id}-title`}>標題（可以不放）</Label>
                <Input id={`${id}-title`} maxLength={LIMITS.title} placeholder="例如：會員專屬優惠" value={value.title ?? ''} onChange={(e) => set({ title: e.target.value })} />
            </div>
            <div className="space-y-1">
                <Label htmlFor={`${id}-text`}>說明</Label>
                <Textarea id={`${id}-text`} rows={3} placeholder="簡單說明，例如：點下面的按鈕領取" value={value.text ?? ''} onChange={(e) => set({ text: e.target.value })} />
                <p className={`text-xs text-right tabular-nums ${textLength > maxText ? 'text-destructive' : 'text-muted-foreground'}`}>
                    {textLength} / {maxText}
                    {hasHeader && '（有圖或標題時最多 60 字）'}
                </p>
            </div>
            <div className="space-y-2">
                <Label>按鈕（最多 {LIMITS.buttons} 個）</Label>
                {value.buttons.map((b, j) => {
                    const action = ACTIONS.find((a) => a.value === b.action) ?? ACTIONS[0];
                    return (
                        <div key={j} className="rounded-md border p-3 space-y-2">
                            <div className="flex gap-2">
                                <Input
                                    aria-label={`按鈕 ${j + 1} 文字`}
                                    className="flex-1"
                                    maxLength={LIMITS.label}
                                    placeholder="按鈕上的字"
                                    value={b.label}
                                    onChange={(e) => updateButton(j, { label: e.target.value })}
                                />
                                <Select value={b.action} onValueChange={(v) => updateButton(j, { action: v as ButtonAction })}>
                                    <SelectTrigger className="w-40" aria-label={`按鈕 ${j + 1} 動作`}>
                                        <SelectValue />
                                    </SelectTrigger>
                                    <SelectContent>
                                        {ACTIONS.map((a) => (
                                            <SelectItem key={a.value} value={a.value}>
                                                {a.label}
                                            </SelectItem>
                                        ))}
                                    </SelectContent>
                                </Select>
                                <Button
                                    variant="ghost"
                                    size="icon"
                                    aria-label={`刪除按鈕 ${j + 1}`}
                                    onClick={() => set({ buttons: value.buttons.filter((_, k) => k !== j) })}
                                >
                                    <X className="h-4 w-4" />
                                </Button>
                            </div>
                            <Input
                                aria-label={`按鈕 ${j + 1} 內容`}
                                maxLength={b.action === 'uri' ? 1000 : LIMITS.value}
                                placeholder={action.placeholder}
                                value={b.value}
                                onChange={(e) => updateButton(j, { value: e.target.value })}
                            />
                            <p className="text-xs text-muted-foreground">{action.hint}</p>
                        </div>
                    );
                })}
                {value.buttons.length < LIMITS.buttons && (
                    <Button variant="outline" size="sm" onClick={() => set({ buttons: [...value.buttons, { label: '', action: 'uri', value: '' }] })}>
                        <Plus className="h-4 w-4" />
                        加一個按鈕
                    </Button>
                )}
            </div>
        </div>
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
        <div className="flex items-center gap-3">
            {imageId ? (
                <img src={imageSrc(imageId)} alt="已上傳的圖片" className="h-20 w-28 rounded-md border object-cover bg-muted" />
            ) : (
                <div className="h-20 w-28 rounded-md border border-dashed flex items-center justify-center text-muted-foreground">
                    <ImagePlus className="h-6 w-6" />
                </div>
            )}
            <div className="space-y-1.5">
                <div className="flex gap-2">
                    <Button variant="outline" size="sm" disabled={busy} onClick={() => input.current?.click()}>
                        {busy && <Loader2 className="h-4 w-4 animate-spin" />}
                        {imageId ? '換一張' : '上傳圖片'}
                    </Button>
                    {optional && imageId && (
                        <Button variant="ghost" size="sm" onClick={() => onChange(null)}>
                            移除
                        </Button>
                    )}
                </div>
                <p className="text-xs text-muted-foreground">JPG 或 PNG。太大的圖會自動縮小到 1 MB 以內。</p>
            </div>
            <input ref={input} type="file" accept="image/*" className="hidden" aria-label="選擇圖片" onChange={(e) => pick(e.target.files?.[0])} />
        </div>
    );
}
