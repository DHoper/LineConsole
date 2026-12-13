import { Button, Flex, Typography } from 'antd';
import { ImageIcon, LayoutTemplate, Type } from 'lucide-react';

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
            <Flex wrap justify="space-between" align="baseline" gap={8}>
                <span className="text-xs text-gray-500">
                    文字裡寫 <Typography.Text code>{'{name}'}</Typography.Text> 會換成客人的 LINE 名字。
                </span>
                <span className="text-xs text-gray-500 tabular-nums">
                    {value.length} / {LIMITS.messages} 則
                </span>
            </Flex>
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
                <Flex wrap align="center" gap={8} className="rounded-lg border border-dashed border-gray-300 p-3">
                    <span className="text-sm text-gray-500 mr-1">加一則：</span>
                    {ADD_BUTTONS.map(({ type, label, icon: Icon }) => (
                        <Button key={type} icon={<Icon size={16} />} onClick={() => onChange([...value, newMessage(type)])}>
                            {label}
                        </Button>
                    ))}
                </Flex>
            )}
        </div>
    );
}
