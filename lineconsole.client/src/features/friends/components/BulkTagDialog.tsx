import { Alert, Modal, Typography } from 'antd';
import { useState } from 'react';

import { type Tag, useChangeFriendTags } from '@/features/tags/api/tagsAPI';
import { TagPicker } from '@/features/tags/components/TagChip';
import { toast } from '@/libs/ui/toast';

import { formatNumber } from '../utils/format';

interface Props {
    accountId: string;
    mode: 'add' | 'remove';
    friendIds: string[];
    tags: Tag[];
    onClose: () => void;
    onDone: () => void;
}

/** 勾選的好友一次貼上（或拿掉）幾個標籤 */
export default function BulkTagDialog({ accountId, mode, friendIds, tags, onClose, onDone }: Props) {
    const [tagIds, setTagIds] = useState<string[]>([]);
    const change = useChangeFriendTags(accountId);
    const adding = mode === 'add';

    const submit = () => {
        if (tagIds.length === 0) {
            toast.warning('請選擇標籤');
            return;
        }
        change.mutate(adding ? { friendIds, addTagIds: tagIds } : { friendIds, removeTagIds: tagIds }, {
            onSuccess: (res) => {
                const r = res.data;
                toast.success(adding ? `已貼上 ${formatNumber(r?.added ?? 0)} 個標籤` : `已拿掉 ${formatNumber(r?.removed ?? 0)} 個標籤`);
                onDone();
            },
        });
    };

    return (
        <Modal
            open
            title={adding ? '貼上標籤' : '拿掉標籤'}
            onCancel={onClose}
            cancelText="取消"
            okText={adding ? '貼上' : '拿掉'}
            okButtonProps={{ danger: !adding, disabled: change.isPending, loading: change.isPending }}
            onOk={submit}
        >
            <div className="flex flex-col gap-3">
                <Typography.Paragraph type="secondary" className="!mb-0">
                    {adding ? `替選取的 ${formatNumber(friendIds.length)} 位好友貼上：` : `從選取的 ${formatNumber(friendIds.length)} 位好友身上拿掉：`}
                </Typography.Paragraph>
                <TagPicker tags={tags} value={tagIds} onChange={setTagIds} aria-label="標籤" />
                {adding && <Alert type="info" showIcon title="已經有的標籤不會重複貼。符合分眾選單規則的好友，選單會自動換。" />}
            </div>
        </Modal>
    );
}
