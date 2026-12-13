import { Loader2, Search } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { useFriends } from '@/features/friends/api/friendsAPI';

import { type MessageItem, useBroadcastActions } from '../api/broadcastsAPI';

const MAX = 10;

/** 先發給自己或同事看看效果（最多 10 位，還在追蹤的好友） */
export default function TestSendDialog({ accountId, messages, onClose }: { accountId: string; messages: MessageItem[]; onClose: () => void }) {
    const [keyword, setKeyword] = useState('');
    const [selected, setSelected] = useState<Map<string, string>>(new Map());
    const { data, isFetching } = useFriends(accountId, { status: 'following', keyword: keyword.trim() || undefined, page: 1, pageSize: 20 });
    const { test } = useBroadcastActions(accountId);

    const toggle = (id: string, name: string) =>
        setSelected((prev) => {
            const next = new Map(prev);
            if (next.has(id)) next.delete(id);
            else if (next.size < MAX) next.set(id, name);
            return next;
        });

    const send = () =>
        test.mutate(
            { messages, friendIds: [...selected.keys()] },
            {
                onSuccess: (res) => {
                    toast.success(`已發送測試訊息給 ${res.data?.recipients ?? selected.size} 位`);
                    onClose();
                },
            },
        );

    return (
        <Dialog open onOpenChange={(o) => !o && onClose()}>
            <DialogContent className="max-w-md">
                <DialogHeader>
                    <DialogTitle>測試發送</DialogTitle>
                    <DialogDescription>用目前編輯中的內容，發給幾位好友看看（最多 {MAX} 位）。測試訊息也會用掉 LINE 的訊息則數。</DialogDescription>
                </DialogHeader>

                <div className="relative">
                    <Search className="absolute left-2.5 top-2.5 h-4 w-4 text-muted-foreground" />
                    <Input className="pl-8" placeholder="搜尋好友名稱" value={keyword} onChange={(e) => setKeyword(e.target.value)} />
                </div>

                <div className="max-h-72 overflow-y-auto rounded-md border divide-y">
                    {(data?.items ?? []).map((f) => {
                        const name = f.displayName || f.lineUserId;
                        const checked = selected.has(f.id);
                        return (
                            <label key={f.id} className="flex items-center gap-3 px-3 py-2 text-sm cursor-pointer hover:bg-muted/50">
                                <input
                                    type="checkbox"
                                    checked={checked}
                                    disabled={!checked && selected.size >= MAX}
                                    onChange={() => toggle(f.id, name)}
                                    aria-label={`選擇 ${name}`}
                                />
                                <span className="truncate">{name}</span>
                            </label>
                        );
                    })}
                    {!isFetching && (data?.items.length ?? 0) === 0 && <p className="p-4 text-center text-sm text-muted-foreground">找不到好友</p>}
                </div>

                {selected.size > 0 && <p className="text-xs text-muted-foreground truncate">已選：{[...selected.values()].join('、')}</p>}

                <div className="flex justify-end gap-2">
                    <Button variant="outline" onClick={onClose}>
                        取消
                    </Button>
                    <Button disabled={selected.size === 0 || test.isPending} onClick={send}>
                        {test.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                        發送給 {selected.size} 位
                    </Button>
                </div>
            </DialogContent>
        </Dialog>
    );
}
