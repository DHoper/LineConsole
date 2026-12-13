import { ImageIcon, LayoutTemplate, Type } from 'lucide-react';

import { Button } from '@/components/ui/button';
import { LIMITS, type MessageItem, type MessageKind, newMessage } from '@/features/broadcasts/api/broadcastsAPI';
import MessageEditor from '@/features/broadcasts/components/MessageEditor';

const ADD_BUTTONS: { type: MessageKind; label: string; icon: typeof Type }[] = [
    { type: 'text', label: '文字', icon: Type },
    { type: 'image', label: '圖片', icon: ImageIcon },
    { type: 'buttons', label: '按鈕卡片', icon: LayoutTemplate },
];

interface MessageListProps {
    accountId: string;
    value: MessageItem[];
    onChange: (value: MessageItem[]) => void;
}

/** 回覆的內容：最多 5 則，可以是文字、圖片、按鈕卡片（跟推播用同一個編輯器） */
export default function MessageList({ accountId, value, onChange }: MessageListProps) {
    return (
        <div className="space-y-3">
            <div className="flex flex-wrap items-baseline justify-between gap-2">
                <p className="text-xs text-muted-foreground">
                    文字裡寫 <code className="rounded bg-muted px-1">{'{name}'}</code> 會換成客人的 LINE 名字。
                </p>
                <span className="text-xs text-muted-foreground tabular-nums">
                    {value.length} / {LIMITS.messages} 則
                </span>
            </div>
            {value.map((m, i) => (
                <MessageEditor
                    key={i}
                    accountId={accountId}
                    index={i}
                    total={value.length}
                    value={m}
                    onChange={(v) => onChange(value.map((x, k) => (k === i ? v : x)))}
                    onMove={(d) => {
                        const next = [...value];
                        [next[i], next[i + d]] = [next[i + d], next[i]];
                        onChange(next);
                    }}
                    onRemove={() => onChange(value.filter((_, k) => k !== i))}
                />
            ))}
            {value.length < LIMITS.messages && (
                <div className="flex flex-wrap items-center gap-2 rounded-lg border border-dashed p-3">
                    <span className="text-sm text-muted-foreground mr-1">加一則：</span>
                    {ADD_BUTTONS.map(({ type, label, icon: Icon }) => (
                        <Button key={type} type="button" variant="outline" size="sm" onClick={() => onChange([...value, newMessage(type)])}>
                            <Icon className="h-4 w-4" />
                            {label}
                        </Button>
                    ))}
                </div>
            )}
        </div>
    );
}
