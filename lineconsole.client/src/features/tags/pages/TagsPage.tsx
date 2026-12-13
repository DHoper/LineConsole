import { Alert, Button, Card, Empty, Flex, Form, Input, Modal, Select, Space, Switch, Tabs, Tag as AntTag, Tooltip, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ArrowRight, Pencil, Plus, Tags as TagsIcon, Trash2, Zap } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { formatNumber } from '@/features/friends/utils/format';
import { toast } from '@/libs/ui/toast';
import { cn } from '@/libs/ui/utils';

import {
    type AutoTagTrigger,
    type KeywordMatch,
    type SaveTagRuleInput,
    type Tag,
    TAG_COLORS,
    type TagColor,
    type TagRule,
    useDeleteTag,
    useDeleteTagRule,
    usePostbackOptions,
    useSaveTag,
    useSaveTagRule,
    useTagRules,
    useTags,
} from '../api/tagsAPI';
import ConfirmDialog from '../components/ConfirmDialog';
import NoAccount from '../components/NoAccount';
import { TagChip } from '../components/TagChip';
import { COLOR_NAMES, SWATCH } from '../components/tagColors';

const TRIGGER_TEXT: Record<AutoTagTrigger, string> = {
    Follow: '加入好友時',
    Postback: '點了圖文選單的某一格',
    Keyword: '傳了某個關鍵字',
};

/**
 * 標籤：替好友分類（常客、VIP、對優惠有興趣…）。
 * 可以手動貼（好友管理頁）、用 CSV 匯入，或用下面的「自動貼標籤」規則，
 * 貼好之後到「分眾」頁組合條件，給不同的人看不同的圖文選單、之後推播也用得到。
 */
export default function TagsPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const { data: tags = [], isLoading } = useTags(accountId);
    const { data: rules = [] } = useTagRules(accountId);
    const [editing, setEditing] = useState<Tag | 'new' | null>(null);
    const [deleting, setDeleting] = useState<Tag | null>(null);
    const deleteTag = useDeleteTag(accountId);

    if (!account) return <NoAccount title="標籤" />;

    const columns: ColumnsType<Tag> = [
        { title: '標籤', key: 'tag', render: (_, t) => <TagChip tag={t} /> },
        {
            title: '好友人數',
            key: 'friendCount',
            align: 'right',
            render: (_, t) => (
                <Link to={`/friends?tag=${t.id}`} className="tabular-nums">
                    {formatNumber(t.friendCount)}
                </Link>
            ),
        },
        { title: '自動貼標規則', key: 'ruleCount', align: 'right', render: (_, t) => <span className="tabular-nums">{t.ruleCount || '—'}</span> },
        { title: '', key: 'actions', align: 'right', width: 96, render: (_, t) => <TagActions tag={t} onEdit={setEditing} onDelete={setDeleting} /> },
    ];

    return (
        <Page
            title="標籤"
            description={
                <>
                    替好友分類。可以在<Link to="/friends">好友管理</Link>手動貼、用 CSV 匯入，或設定下面的規則自動貼；
                    貼好後到<Link to="/segments">分眾</Link>組合條件。
                </>
            }
            extra={
                <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditing('new')}>
                    新增標籤
                </Button>
            }
        >
            <Tabs
                defaultActiveKey="tags"
                items={[
                    {
                        key: 'tags',
                        label: (
                            <span className="inline-flex items-center gap-1.5">
                                <TagsIcon size={16} />
                                標籤列表
                                {tags.length > 0 && <AntTag className="!me-0">{tags.length}</AntTag>}
                            </span>
                        ),
                        children: (
                            <Card title="標籤列表" extra={<Typography.Text type="secondary" className="hidden text-xs sm:inline">人數只算目前還在追蹤的好友。</Typography.Text>}>
                                <Typography.Paragraph type="secondary" className="!mb-3 text-sm sm:hidden">
                                    人數只算目前還在追蹤的好友。
                                </Typography.Paragraph>
                                <ResponsiveTable<Tag>
                                    rowKey="id"
                                    loading={isLoading}
                                    dataSource={tags}
                                    columns={columns}
                                    pagination={tags.length > 20 ? { pageSize: 20 } : false}
                                    locale={{
                                        emptyText: (
                                            <Empty description="還沒有標籤。先新增一個，例如「常客」、「VIP」。" className="py-6">
                                                <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditing('new')}>
                                                    新增標籤
                                                </Button>
                                            </Empty>
                                        ),
                                    }}
                                    mobileCard={(t) => (
                                        <Card size="small">
                                            <Flex align="center" justify="space-between" gap={8}>
                                                <TagChip tag={t} />
                                                <TagActions tag={t} onEdit={setEditing} onDelete={setDeleting} />
                                            </Flex>
                                            <div className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-sm text-gray-500">
                                                <span>
                                                    好友人數：
                                                    <Link to={`/friends?tag=${t.id}`} className="tabular-nums">
                                                        {formatNumber(t.friendCount)}
                                                    </Link>
                                                </span>
                                                <span>自動貼標規則：{t.ruleCount || '—'}</span>
                                            </div>
                                        </Card>
                                    )}
                                />
                            </Card>
                        ),
                    },
                    {
                        key: 'rules',
                        label: (
                            <span className="inline-flex items-center gap-1.5">
                                <Zap size={16} />
                                自動貼標籤
                                {rules.length > 0 && <AntTag className="!me-0">{rules.length}</AntTag>}
                            </span>
                        ),
                        children: <RulesCard accountId={accountId} tags={tags} />,
                    },
                ]}
            />

            {editing && <TagDialog accountId={accountId} tag={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}

            <ConfirmDialog
                open={!!deleting}
                title={`刪除標籤「${deleting?.name}」？`}
                pending={deleteTag.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    deleteTag.mutate(deleting.id, {
                        onSuccess: () => {
                            toast.success('已刪除標籤');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>會從所有好友身上拿掉這個標籤{deleting && deleting.ruleCount > 0 && `，${deleting.ruleCount} 條自動貼標規則也會一起刪除`}。刪掉就無法復原。</p>
            </ConfirmDialog>
        </Page>
    );
}

function TagActions({ tag, onEdit, onDelete }: { tag: Tag; onEdit: (t: Tag) => void; onDelete: (t: Tag) => void }) {
    return (
        <Space size={4}>
            <Tooltip title="編輯">
                <Button type="text" aria-label={`編輯「${tag.name}」`} icon={<Pencil size={16} />} onClick={() => onEdit(tag)} />
            </Tooltip>
            <Tooltip title="刪除">
                <Button type="text" danger aria-label={`刪除「${tag.name}」`} icon={<Trash2 size={16} />} onClick={() => onDelete(tag)} />
            </Tooltip>
        </Space>
    );
}

function TagDialog({ accountId, tag, onClose }: { accountId: string; tag: Tag | null; onClose: () => void }) {
    const [name, setName] = useState(tag?.name ?? '');
    const [color, setColor] = useState<TagColor>(tag?.color ?? 'green');
    const save = useSaveTag(accountId);

    const submit = () => {
        if (!name.trim()) {
            toast.warning('請輸入標籤名稱');
            return;
        }
        save.mutate(
            { id: tag?.id, input: { name: name.trim(), color } },
            {
                onSuccess: () => {
                    toast.success(tag ? '已更新標籤' : '已新增標籤');
                    onClose();
                },
            },
        );
    };

    return (
        <Modal open title={tag ? '編輯標籤' : '新增標籤'} onCancel={onClose} footer={null} width={{ xs: '100%', sm: 480 }} destroyOnHidden>
            <Form layout="vertical" onFinish={submit} className="pt-2">
                <Form.Item label="名稱" htmlFor="tag-name" extra="最多 30 個字，好友看不到標籤。">
                    <Input id="tag-name" value={name} onChange={(e) => setName(e.target.value)} maxLength={30} showCount placeholder="例如：常客" autoFocus />
                </Form.Item>
                <Form.Item label="顏色">
                    <div className="flex flex-wrap gap-2.5" role="radiogroup" aria-label="顏色">
                        {TAG_COLORS.map((c) => (
                            <button
                                key={c}
                                type="button"
                                role="radio"
                                aria-checked={color === c}
                                aria-label={COLOR_NAMES[c]}
                                title={COLOR_NAMES[c]}
                                onClick={() => setColor(c)}
                                className={cn(
                                    'h-8 w-8 cursor-pointer rounded-full border-2 border-solid border-white shadow-sm ring-offset-1 dark:border-gray-900',
                                    SWATCH[c],
                                    color === c ? 'ring-2 ring-gray-800 dark:ring-gray-100' : 'ring-1 ring-gray-200 dark:ring-gray-700',
                                )}
                            />
                        ))}
                    </div>
                </Form.Item>
                <Form.Item label="預覽">
                    <TagChip tag={{ id: '', name: name.trim() || '標籤名稱', color }} />
                </Form.Item>
                <Flex justify="end" gap={8} wrap>
                    <Button autoInsertSpace={false} onClick={onClose}>
                        取消
                    </Button>
                    <Button autoInsertSpace={false} type="primary" htmlType="submit" loading={save.isPending}>
                        儲存
                    </Button>
                </Flex>
            </Form>
        </Modal>
    );
}

// ---------- 自動貼標籤 ----------

function RulesCard({ accountId, tags }: { accountId: string; tags: Tag[] }) {
    const { data: rules = [], isLoading } = useTagRules(accountId);
    const [editing, setEditing] = useState<TagRule | 'new' | null>(null);
    const [deleting, setDeleting] = useState<TagRule | null>(null);
    const save = useSaveTagRule(accountId);
    const remove = useDeleteTagRule(accountId);

    const toggle = (r: TagRule, enabled: boolean) =>
        save.mutate(
            { id: r.id, input: { tagId: r.tagId, trigger: r.trigger, value: r.value, match: r.match, enabled } },
            { onSuccess: () => toast.success(enabled ? '規則已啟用' : '規則已暫停') },
        );

    const ruleText = (r: TagRule) => (
        <div className={cn('flex min-w-0 flex-wrap items-center gap-2 text-sm', !r.enabled && 'opacity-60')}>
            <span>{r.description}</span>
            <ArrowRight size={16} className="shrink-0 text-gray-400" aria-label="就貼上" />
            <TagChip tag={{ id: r.tagId, name: r.tagName, color: r.tagColor }} />
        </div>
    );
    const statusOf = (r: TagRule) => (
        <Space size={8}>
            <Switch checked={r.enabled} onChange={(v) => toggle(r, v)} aria-label={r.enabled ? '暫停規則' : '啟用規則'} />
            {r.enabled ? <AntTag color="green">啟用中</AntTag> : <AntTag>已暫停</AntTag>}
        </Space>
    );
    const actionsOf = (r: TagRule) => (
        <Space size={4}>
            <Tooltip title="編輯">
                <Button type="text" aria-label="編輯規則" icon={<Pencil size={16} />} onClick={() => setEditing(r)} />
            </Tooltip>
            <Tooltip title="刪除">
                <Button type="text" danger aria-label="刪除規則" icon={<Trash2 size={16} />} onClick={() => setDeleting(r)} />
            </Tooltip>
        </Space>
    );

    const columns: ColumnsType<TagRule> = [
        { title: '當好友…就貼上', key: 'rule', render: (_, r) => ruleText(r) },
        { title: '狀態', key: 'enabled', width: 150, render: (_, r) => statusOf(r) },
        { title: '', key: 'actions', align: 'right', width: 96, render: (_, r) => actionsOf(r) },
    ];

    return (
        <Card
            title={
                <span className="inline-flex items-center gap-2">
                    <Zap size={16} />
                    自動貼標籤
                </span>
            }
            extra={
                <Button icon={<Plus size={16} />} disabled={tags.length === 0} onClick={() => setEditing('new')}>
                    新增規則
                </Button>
            }
        >
            <div className="space-y-4">
                <Alert type="info" showIcon title="好友做了某件事（加入、點圖文選單、傳關鍵字）就自動貼上標籤。只對設定之後發生的事有效。" />
                <ResponsiveTable<TagRule>
                    rowKey="id"
                    loading={isLoading}
                    dataSource={rules}
                    columns={columns}
                    pagination={false}
                    locale={{
                        emptyText: (
                            <Empty
                                className="py-6"
                                description={tags.length === 0 ? '先新增標籤，才能設定自動貼標規則。' : '還沒有規則。例如：好友傳「訂位」就貼上「想訂位」。'}
                            >
                                {tags.length > 0 && (
                                    <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditing('new')}>
                                        新增規則
                                    </Button>
                                )}
                            </Empty>
                        ),
                    }}
                    mobileCard={(r) => (
                        <Card size="small">
                            {ruleText(r)}
                            <Flex align="center" justify="space-between" gap={8} wrap className="mt-3">
                                {statusOf(r)}
                                {actionsOf(r)}
                            </Flex>
                        </Card>
                    )}
                />
            </div>

            {editing && <RuleDialog accountId={accountId} tags={tags} rule={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}

            <ConfirmDialog
                open={!!deleting}
                title="刪除這條規則？"
                pending={remove.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    remove.mutate(deleting.id, {
                        onSuccess: () => {
                            toast.success('已刪除規則');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>已經貼上的標籤不會被拿掉，只是之後不會再自動貼。</p>
            </ConfirmDialog>
        </Card>
    );
}

function RuleDialog({ accountId, tags, rule, onClose }: { accountId: string; tags: Tag[]; rule: TagRule | null; onClose: () => void }) {
    const [trigger, setTrigger] = useState<AutoTagTrigger>(rule?.trigger ?? 'Keyword');
    const [value, setValue] = useState(rule?.value ?? '');
    const [match, setMatch] = useState<KeywordMatch>(rule?.match ?? 'Exact');
    const [tagId, setTagId] = useState(rule?.tagId ?? tags[0]?.id ?? '');
    const { data: options = [] } = usePostbackOptions(accountId);
    // 已經存的 Postback 資料可能不在目前的選單裡（選單改過），那就用手動輸入顯示
    const [manual, setManual] = useState(() => !!rule && rule.trigger === 'Postback' && !!rule.value);
    const useManual = manual || options.length === 0;
    const save = useSaveTagRule(accountId);

    const submit = () => {
        if (!tagId) {
            toast.warning('請選擇要貼的標籤');
            return;
        }
        if (trigger !== 'Follow' && !value.trim()) {
            toast.warning(trigger === 'Keyword' ? '請輸入關鍵字' : '請選擇圖文選單的區塊');
            return;
        }
        const input: SaveTagRuleInput = {
            tagId,
            trigger,
            value: trigger === 'Follow' ? null : value.trim(),
            match,
            enabled: rule?.enabled ?? true,
        };
        save.mutate(
            { id: rule?.id, input },
            {
                onSuccess: () => {
                    toast.success(rule ? '已更新規則' : '已新增規則');
                    onClose();
                },
            },
        );
    };

    return (
        <Modal open title={rule ? '編輯規則' : '新增自動貼標規則'} onCancel={onClose} footer={null} width={{ xs: '100%', sm: 560 }} destroyOnHidden>
            <Form layout="vertical" onFinish={submit} className="pt-2">
                <Card size="small" title="1. 當好友…" className="!mb-3">
                    <Form.Item
                        className="!mb-0"
                        extra={trigger === 'Follow' ? '包含封鎖後又解除封鎖的人。LINE 不會告訴我們好友是從哪個管道加入的。' : undefined}
                    >
                        <Select
                            value={trigger}
                            onChange={(v) => {
                                setTrigger(v);
                                setValue('');
                            }}
                            aria-label="觸發條件"
                            options={(Object.keys(TRIGGER_TEXT) as AutoTagTrigger[]).map((t) => ({ value: t, label: TRIGGER_TEXT[t] }))}
                        />
                    </Form.Item>

                    {trigger === 'Keyword' && (
                        <div className="mt-4">
                            <div className="grid grid-cols-1 gap-x-3 sm:grid-cols-[1fr_10rem]">
                                <Form.Item label="關鍵字" htmlFor="rule-keyword" className="!mb-2">
                                    <Input id="rule-keyword" value={value} onChange={(e) => setValue(e.target.value)} maxLength={100} placeholder="例如：訂位" />
                                </Form.Item>
                                <Form.Item label="比對方式" className="!mb-2">
                                    <Select
                                        value={match}
                                        onChange={setMatch}
                                        aria-label="比對方式"
                                        options={[
                                            { value: 'Exact', label: '完全一樣' },
                                            { value: 'Contains', label: '訊息裡有' },
                                        ]}
                                    />
                                </Form.Item>
                            </div>
                            <Typography.Text type="secondary" className="text-xs">
                                不分大小寫、會忽略前後空白。「訊息裡有」：好友傳「我想訂位」也算。
                            </Typography.Text>
                        </div>
                    )}

                    {trigger === 'Postback' && (
                        <Form.Item
                            label="圖文選單的區塊"
                            htmlFor="rule-postback"
                            className="!mt-4 !mb-0"
                            help={
                                <>
                                    {options.length === 0
                                        ? '目前的圖文選單沒有設成「Postback」的區塊：到圖文選單把某一格的動作改成 Postback，就能在這裡選。'
                                        : '只有動作設成「Postback」的區塊會出現在這裡。'}
                                    {options.length > 0 && (
                                        <Button type="link" size="small" className="!h-auto !p-0 !ps-1" onClick={() => setManual((m) => !m)}>
                                            {useManual ? '從清單選' : '自己輸入'}
                                        </Button>
                                    )}
                                </>
                            }
                        >
                            {useManual ? (
                                <Input id="rule-postback" value={value} onChange={(e) => setValue(e.target.value)} maxLength={300} placeholder="區塊的 Postback 資料" />
                            ) : (
                                <Select
                                    id="rule-postback"
                                    value={value || undefined}
                                    onChange={setValue}
                                    aria-label="圖文選單的區塊"
                                    placeholder="選擇區塊"
                                    options={options.map((o) => ({
                                        key: `${o.menuName}-${o.areaNumber}-${o.data}`,
                                        value: o.data,
                                        label: `${o.menuName}・第 ${o.areaNumber} 格（${o.data}）`,
                                    }))}
                                />
                            )}
                        </Form.Item>
                    )}
                </Card>

                <Card size="small" title="2. 就貼上標籤" className="!mb-4">
                    <Form.Item className="!mb-0">
                        <Select
                            value={tagId || undefined}
                            onChange={setTagId}
                            aria-label="要貼的標籤"
                            placeholder="選擇標籤"
                            options={tags.map((t) => ({ value: t.id, label: <TagChip tag={t} /> }))}
                        />
                    </Form.Item>
                </Card>

                <Flex justify="end" gap={8} wrap>
                    <Button autoInsertSpace={false} onClick={onClose}>
                        取消
                    </Button>
                    <Button autoInsertSpace={false} type="primary" htmlType="submit" loading={save.isPending}>
                        儲存
                    </Button>
                </Flex>
            </Form>
        </Modal>
    );
}
