import { Button, Checkbox, Empty, Flex, Input, Modal, Spin, Tag, Typography } from 'antd';
import { Search } from 'lucide-react';
import { useState } from 'react';

import { useFriends } from '@/features/friends/api/friendsAPI';
import { toast } from '@/libs/ui/toast';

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

    const items = data?.items ?? [];

    return (
        <Modal
            open
            title="測試發送"
            onCancel={onClose}
            width={{ xs: '100%', sm: 480 }}
            footer={
                <Flex wrap justify="end" gap={8}>
                    <Button onClick={onClose}>取消</Button>
                    <Button type="primary" loading={test.isPending} disabled={selected.size === 0 || test.isPending} onClick={send}>
                        發送給 {selected.size} 位
                    </Button>
                </Flex>
            }
        >
            <div className="space-y-3">
                <Typography.Paragraph type="secondary" style={{ margin: 0 }}>
                    用目前編輯中的內容，發給幾位好友看看（最多 {MAX} 位）。測試訊息也會用掉 LINE 的訊息則數。
                </Typography.Paragraph>

                <Input
                    allowClear
                    prefix={<Search size={16} className="text-black/40" />}
                    placeholder="搜尋好友名稱"
                    value={keyword}
                    onChange={(e) => setKeyword(e.target.value)}
                />

                <Spin spinning={isFetching}>
                    <div className="max-h-72 overflow-y-auto rounded-lg border border-black/10 dark:border-white/15 divide-y divide-black/5 dark:divide-white/10">
                        {items.map((f) => {
                            const name = f.displayName || f.lineUserId;
                            const checked = selected.has(f.id);
                            return (
                                <label key={f.id} className="flex items-center gap-3 px-3 py-2.5 text-sm cursor-pointer hover:bg-black/[0.03] dark:hover:bg-white/[0.05]">
                                    <Checkbox
                                        checked={checked}
                                        disabled={!checked && selected.size >= MAX}
                                        onChange={() => toggle(f.id, name)}
                                        aria-label={`選擇 ${name}`}
                                    />
                                    <span className="truncate">{name}</span>
                                </label>
                            );
                        })}
                        {!isFetching && items.length === 0 && <Empty className="py-6" image={Empty.PRESENTED_IMAGE_SIMPLE} description="找不到好友" />}
                        {isFetching && items.length === 0 && <div className="h-24" />}
                    </div>
                </Spin>

                {selected.size > 0 && (
                    <div className="space-y-1">
                        <Typography.Text type="secondary" className="text-xs">
                            已選：
                        </Typography.Text>
                        <Flex wrap gap={4}>
                            {[...selected.entries()].map(([id, name]) => (
                                <Tag key={id} closable onClose={() => toggle(id, name)} style={{ marginInlineEnd: 0 }}>
                                    {name}
                                </Tag>
                            ))}
                        </Flex>
                    </div>
                )}
            </div>
        </Modal>
    );
}
