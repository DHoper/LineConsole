import { Button, Input, Popover, Tag, theme } from 'antd';
import { Check, ChevronDown, X } from 'lucide-react';
import { useState } from 'react';

import { cn } from '@/libs/ui/utils';

import type { TagColor } from '../api/tagsAPI';

/** 我們的顏色對到 Ant Design 內建的標籤顏色 */
const ANTD_COLOR: Record<TagColor, string | undefined> = {
    gray: undefined,
    red: 'red',
    orange: 'orange',
    amber: 'gold',
    green: 'green',
    teal: 'cyan',
    blue: 'blue',
    indigo: 'geekblue',
    purple: 'purple',
    pink: 'magenta',
};

interface ChipTag {
    id: string;
    name: string;
    color: string;
}

export function TagChip({ tag, onRemove, className }: { tag: ChipTag; onRemove?: () => void; className?: string }) {
    const color = ANTD_COLOR[tag.color as TagColor];
    return (
        <Tag color={color} bordered className={cn('!me-0 inline-flex max-w-40 items-center gap-1 align-middle', className)}>
            <span className="truncate">{tag.name}</span>
            {onRemove && (
                <button
                    type="button"
                    onClick={onRemove}
                    className="-me-1 inline-flex cursor-pointer items-center rounded-full border-0 bg-transparent p-0.5 text-inherit hover:bg-black/10"
                    aria-label={`移除「${tag.name}」`}
                >
                    <X size={12} />
                </button>
            )}
        </Tag>
    );
}

interface TagPickerProps {
    tags: ChipTag[];
    value: string[];
    onChange: (ids: string[]) => void;
    placeholder?: string;
    /** 不能選的標籤（例如已經放在另一組條件裡）和原因 */
    disabled?: Record<string, string>;
    id?: string;
    'aria-label'?: string;
}

/** 選多個標籤：點開一個可以搜尋的清單，勾選的顯示成小標籤 */
export function TagPicker({ tags, value, onChange, placeholder = '選擇標籤', disabled = {}, id, ...rest }: TagPickerProps) {
    const { token } = theme.useToken();
    const [open, setOpen] = useState(false);
    const [search, setSearch] = useState('');
    const selected = tags.filter((t) => value.includes(t.id));
    const shown = tags.filter((t) => t.name.toLowerCase().includes(search.trim().toLowerCase()));
    const toggle = (tagId: string) => onChange(value.includes(tagId) ? value.filter((v) => v !== tagId) : [...value, tagId]);

    const content = (
        <div className="w-64 max-w-[calc(100vw-48px)]">
            {tags.length > 6 && <Input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="搜尋標籤" size="small" className="!mb-2" allowClear />}
            <div className="max-h-64 overflow-y-auto" role="listbox" aria-multiselectable>
                {shown.length === 0 && <p className="m-0 px-2 py-3 text-sm text-gray-500">沒有標籤</p>}
                {shown.map((t) => {
                    const checked = value.includes(t.id);
                    const reason = !checked ? disabled[t.id] : undefined;
                    return (
                        <button
                            key={t.id}
                            type="button"
                            role="option"
                            aria-selected={checked}
                            disabled={!!reason}
                            title={reason}
                            onClick={() => toggle(t.id)}
                            className="flex w-full cursor-pointer items-center gap-2 rounded-md border-0 bg-transparent px-2 py-1.5 text-left text-sm hover:bg-black/5 disabled:cursor-not-allowed disabled:opacity-50 disabled:hover:bg-transparent dark:hover:bg-white/10"
                        >
                            <span
                                className="flex h-4 w-4 shrink-0 items-center justify-center rounded border border-solid"
                                style={checked ? { borderColor: token.colorPrimary, background: token.colorPrimary, color: '#fff' } : { borderColor: token.colorBorder }}
                            >
                                {checked && <Check size={12} />}
                            </span>
                            <TagChip tag={t} />
                            {reason && <span className="ml-auto text-xs text-gray-500">{reason}</span>}
                        </button>
                    );
                })}
            </div>
        </div>
    );

    return (
        <div className="space-y-2">
            <Popover open={open} onOpenChange={setOpen} trigger="click" placement="bottomLeft" content={content} arrow={false}>
                <Button id={id} block className="!justify-between !font-normal" aria-label={rest['aria-label']} icon={<ChevronDown size={16} className="opacity-50" />} iconPlacement="end">
                    <span className={selected.length ? '' : 'text-gray-400'}>{selected.length ? `已選 ${selected.length} 個` : placeholder}</span>
                </Button>
            </Popover>
            {selected.length > 0 && (
                <div className="flex flex-wrap gap-1">
                    {selected.map((t) => (
                        <TagChip key={t.id} tag={t} onRemove={() => toggle(t.id)} />
                    ))}
                </div>
            )}
        </div>
    );
}
