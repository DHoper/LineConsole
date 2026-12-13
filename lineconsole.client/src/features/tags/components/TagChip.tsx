import { Check, ChevronDown, X } from 'lucide-react';
import { useState } from 'react';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { cn } from '@/libs/ui/utils';

import type { TagColor } from '../api/tagsAPI';

/** 每個顏色的樣式要寫成完整的字，Tailwind 才會產生出來（不能用字串拼） */
const CHIP: Record<TagColor, string> = {
    gray: 'bg-gray-100 text-gray-700 border-gray-200 dark:bg-gray-800 dark:text-gray-200 dark:border-gray-700',
    red: 'bg-red-50 text-red-700 border-red-200 dark:bg-red-950 dark:text-red-200 dark:border-red-900',
    orange: 'bg-orange-50 text-orange-700 border-orange-200 dark:bg-orange-950 dark:text-orange-200 dark:border-orange-900',
    amber: 'bg-amber-50 text-amber-800 border-amber-200 dark:bg-amber-950 dark:text-amber-200 dark:border-amber-900',
    green: 'bg-green-50 text-green-700 border-green-200 dark:bg-green-950 dark:text-green-200 dark:border-green-900',
    teal: 'bg-teal-50 text-teal-700 border-teal-200 dark:bg-teal-950 dark:text-teal-200 dark:border-teal-900',
    blue: 'bg-blue-50 text-blue-700 border-blue-200 dark:bg-blue-950 dark:text-blue-200 dark:border-blue-900',
    indigo: 'bg-indigo-50 text-indigo-700 border-indigo-200 dark:bg-indigo-950 dark:text-indigo-200 dark:border-indigo-900',
    purple: 'bg-purple-50 text-purple-700 border-purple-200 dark:bg-purple-950 dark:text-purple-200 dark:border-purple-900',
    pink: 'bg-pink-50 text-pink-700 border-pink-200 dark:bg-pink-950 dark:text-pink-200 dark:border-pink-900',
};

interface ChipTag {
    id: string;
    name: string;
    color: string;
}

export function TagChip({ tag, onRemove, className }: { tag: ChipTag; onRemove?: () => void; className?: string }) {
    const style = CHIP[tag.color as TagColor] ?? CHIP.gray;
    return (
        <span className={cn('inline-flex max-w-40 items-center gap-1 rounded-full border px-2 py-0.5 text-xs font-medium', style, className)}>
            <span className="truncate">{tag.name}</span>
            {onRemove && (
                <button type="button" onClick={onRemove} className="-mr-1 rounded-full p-0.5 hover:bg-black/10" aria-label={`移除「${tag.name}」`}>
                    <X className="h-3 w-3" />
                </button>
            )}
        </span>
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
    const [open, setOpen] = useState(false);
    const [search, setSearch] = useState('');
    const selected = tags.filter((t) => value.includes(t.id));
    const shown = tags.filter((t) => t.name.toLowerCase().includes(search.trim().toLowerCase()));
    const toggle = (tagId: string) => onChange(value.includes(tagId) ? value.filter((v) => v !== tagId) : [...value, tagId]);

    return (
        <div className="space-y-2">
            <Popover open={open} onOpenChange={setOpen}>
                <PopoverTrigger asChild>
                    <Button id={id} type="button" variant="outline" className="w-full justify-between font-normal" aria-label={rest['aria-label']}>
                        <span className={selected.length ? '' : 'text-muted-foreground'}>{selected.length ? `已選 ${selected.length} 個` : placeholder}</span>
                        <ChevronDown className="h-4 w-4 opacity-50" />
                    </Button>
                </PopoverTrigger>
                <PopoverContent className="w-72 p-2" align="start">
                    {tags.length > 6 && <Input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="搜尋標籤" className="mb-2 h-8" />}
                    <div className="max-h-64 overflow-y-auto" role="listbox" aria-multiselectable>
                        {shown.length === 0 && <p className="px-2 py-3 text-sm text-muted-foreground">沒有標籤</p>}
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
                                    className="flex w-full items-center gap-2 rounded-md px-2 py-1.5 text-left text-sm hover:bg-accent disabled:cursor-not-allowed disabled:opacity-50 disabled:hover:bg-transparent"
                                >
                                    <span className={cn('flex h-4 w-4 shrink-0 items-center justify-center rounded border', checked && 'border-primary bg-primary text-primary-foreground')}>
                                        {checked && <Check className="h-3 w-3" />}
                                    </span>
                                    <TagChip tag={t} />
                                    {reason && <span className="ml-auto text-xs text-muted-foreground">{reason}</span>}
                                </button>
                            );
                        })}
                    </div>
                </PopoverContent>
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
