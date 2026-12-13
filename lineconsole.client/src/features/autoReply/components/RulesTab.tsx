import { Button, Card, Empty, Flex, Form, Input, Modal, Select, Space, Switch, Tag } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ArrowDown, ArrowUp, Pencil, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';

import ResponsiveTable from '@/components/ResponsiveTable';
import { type MessageItem, newMessage } from '@/features/broadcasts/api/broadcastsAPI';
import LinePreview from '@/features/broadcasts/components/LinePreview';
import { formatDateTime, formatNumber } from '@/features/friends/utils/format';
import { type KeywordMatch, type Tag as TagItem, useTags } from '@/features/tags/api/tagsAPI';
import ConfirmDialog from '@/features/tags/components/ConfirmDialog';
import { TagChip, TagPicker } from '@/features/tags/components/TagChip';
import { toast } from '@/libs/ui/toast';

import { AUTO_REPLY_LIMITS, type AutoReplyRule, type SaveRuleInput, useAutoReplyActions, useAutoReplyRules } from '../api/autoReplyAPI';
import MessageList from './MessageList';

const MATCH_TEXT: Record<KeywordMatch, string> = { Exact: '整句完全一樣', Contains: '句子裡有這個字' };

const toInput = (r: AutoReplyRule): SaveRuleInput => ({
    name: r.name,
    keywords: r.keywords,
    match: r.match,
    messages: r.messages,
    tagIds: r.tags.map((t) => t.id),
    enabled: r.enabled,
});

/** 關鍵字回覆：客人傳的話符合關鍵字就回固定內容（由上到下比對，第一條符合的才回） */
export default function RulesTab({ accountId, accountName }: { accountId: string; accountName: string }) {
    const { data: rules = [], isLoading } = useAutoReplyRules(accountId);
    const { data: tags = [] } = useTags(accountId);
    const { saveRule, deleteRule, reorder } = useAutoReplyActions(accountId);
    const [editing, setEditing] = useState<AutoReplyRule | 'new' | null>(null);
    const [deleting, setDeleting] = useState<AutoReplyRule | null>(null);
    const full = rules.length >= AUTO_REPLY_LIMITS.rules;

    const move = (i: number, d: -1 | 1) => {
        const ids = rules.map((r) => r.id);
        [ids[i], ids[i + d]] = [ids[i + d], ids[i]];
        reorder.mutate(ids);
    };

    const order = (r: AutoReplyRule, i: number) => (
        <Space size={0}>
            <Button
                type="text"
                size="small"
                icon={<ArrowUp size={16} />}
                aria-label={`「${r.name}」往上移`}
                disabled={i === 0 || reorder.isPending}
                onClick={() => move(i, -1)}
            />
            <Button
                type="text"
                size="small"
                icon={<ArrowDown size={16} />}
                aria-label={`「${r.name}」往下移`}
                disabled={i === rules.length - 1 || reorder.isPending}
                onClick={() => move(i, 1)}
            />
        </Space>
    );

    const summary = (r: AutoReplyRule) => (
        <div className="min-w-0">
            <Flex align="center" gap={6} wrap>
                <span className="font-medium">{r.name}</span>
                {!r.enabled && <Tag className="m-0">已停用</Tag>}
            </Flex>
            <p className="m-0 mt-0.5 text-xs text-gray-500 break-words">
                {MATCH_TEXT[r.match]}：{r.keywords.map((k) => `「${k}」`).join('、')}
            </p>
            {r.tags.length > 0 && (
                <div className="mt-1 flex flex-wrap items-center gap-1">
                    <span className="text-xs text-gray-500">貼標籤</span>
                    {r.tags.map((t) => (
                        <TagChip key={t.id} tag={t} />
                    ))}
                </div>
            )}
        </div>
    );

    const enabledSwitch = (r: AutoReplyRule) => (
        <Switch
            checked={r.enabled}
            aria-label={`啟用「${r.name}」`}
            disabled={saveRule.isPending}
            onChange={(enabled) => saveRule.mutate({ id: r.id, input: { ...toInput(r), enabled } })}
        />
    );

    const actions = (r: AutoReplyRule) => (
        <Space size={4}>
            <Button type="text" icon={<Pencil size={16} />} aria-label={`編輯「${r.name}」`} onClick={() => setEditing(r)} />
            <Button type="text" danger icon={<Trash2 size={16} />} aria-label={`刪除「${r.name}」`} onClick={() => setDeleting(r)} />
        </Space>
    );

    const columns: ColumnsType<AutoReplyRule> = [
        { key: 'order', title: '順序', width: 80, render: (_, r, i) => order(r, i) },
        { key: 'rule', title: '規則', render: (_, r) => summary(r) },
        {
            key: 'hits',
            title: '回覆次數',
            align: 'right',
            width: 200,
            render: (_, r) => (
                <div className="tabular-nums">
                    {formatNumber(r.hitCount)}
                    {r.lastHitAt && <p className="m-0 whitespace-nowrap text-xs text-gray-500">最近 {formatDateTime(r.lastHitAt)}</p>}
                </div>
            ),
        },
        { key: 'enabled', title: '啟用', width: 70, render: (_, r) => enabledSwitch(r) },
        { key: 'actions', width: 100, align: 'right', render: (_, r) => actions(r) },
    ];

    return (
        <Card
            title="關鍵字回覆"
            extra={
                <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditing('new')} disabled={full}>
                    新增規則
                </Button>
            }
        >
            <p className="mb-4 text-sm text-gray-500">
                客人傳的話符合關鍵字，就馬上回固定的內容，也可以順便貼標籤。由上到下比對，只回第一條符合的；全形半形、大小寫都當成一樣。
            </p>
            <ResponsiveTable<AutoReplyRule>
                rowKey="id"
                loading={isLoading}
                columns={columns}
                dataSource={rules}
                pagination={false}
                rowClassName={(r) => (r.enabled ? '' : 'opacity-60')}
                locale={{
                    emptyText: isLoading ? (
                        ' '
                    ) : (
                        <Empty
                            image={Empty.PRESENTED_IMAGE_SIMPLE}
                            description={
                                <span className="text-sm">
                                    還沒有規則。常見的有「營業時間」、「菜單」、「地址」、「怎麼訂位」。圖文選單的按鈕如果是「替好友傳一句話」，也可以用這裡回覆。
                                </span>
                            }
                        >
                            <Button icon={<Plus size={16} />} onClick={() => setEditing('new')}>
                                新增第一條規則
                            </Button>
                        </Empty>
                    ),
                }}
                mobileCard={(r, i) => (
                    <Card size="small" className={r.enabled ? '' : 'opacity-70'}>
                        {summary(r)}
                        <p className="m-0 mt-2 text-xs text-gray-500 tabular-nums">
                            回覆 {formatNumber(r.hitCount)} 次{r.lastHitAt && `・最近 ${formatDateTime(r.lastHitAt)}`}
                        </p>
                        <Flex justify="space-between" align="center" wrap gap={8} className="mt-2 border-t border-gray-100 pt-2">
                            <Flex align="center" gap={4}>
                                {order(r, i)}
                                <span className="ml-2 text-xs text-gray-500">啟用</span>
                                {enabledSwitch(r)}
                            </Flex>
                            {actions(r)}
                        </Flex>
                    </Card>
                )}
            />

            {editing && (
                <RuleDialog
                    accountId={accountId}
                    accountName={accountName}
                    tags={tags}
                    rule={editing === 'new' ? null : editing}
                    onClose={() => setEditing(null)}
                />
            )}

            <ConfirmDialog
                open={!!deleting}
                title={`刪除規則「${deleting?.name}」？`}
                pending={deleteRule.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    deleteRule.mutate(deleting.id, {
                        onSuccess: () => {
                            toast.success('已刪除規則');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>客人再傳這些關鍵字就不會自動回覆了（已經回過的紀錄會留著）。</p>
            </ConfirmDialog>
        </Card>
    );
}

interface RuleDialogProps {
    accountId: string;
    accountName: string;
    tags: TagItem[];
    rule: AutoReplyRule | null;
    onClose: () => void;
}

const FORM_ID = 'auto-reply-rule-form';

function RuleDialog({ accountId, accountName, tags, rule, onClose }: RuleDialogProps) {
    const [name, setName] = useState(rule?.name ?? '');
    const [keywords, setKeywords] = useState<string[]>(rule?.keywords ?? []);
    const [draft, setDraft] = useState('');
    const [match, setMatch] = useState<KeywordMatch>(rule?.match ?? 'Contains');
    const [messages, setMessages] = useState<MessageItem[]>(rule?.messages ?? [newMessage('text')]);
    const [tagIds, setTagIds] = useState<string[]>(rule?.tags.map((t) => t.id) ?? []);
    const { saveRule } = useAutoReplyActions(accountId);

    /** 輸入框裡還沒按 Enter 的字也算進去 */
    const allKeywords = () => {
        const extra = draft.split(/[,，、\n]/).map((k) => k.trim()).filter(Boolean);
        return [...new Set([...keywords, ...extra])];
    };
    const addDraft = () => {
        setKeywords(allKeywords().slice(0, AUTO_REPLY_LIMITS.keywords));
        setDraft('');
    };

    const submit = (e: React.FormEvent) => {
        e.preventDefault();
        const list = allKeywords();
        if (list.length === 0) {
            toast.warning('請至少輸入一個關鍵字');
            return;
        }
        if (tagIds.length > AUTO_REPLY_LIMITS.tagsPerRule) {
            toast.warning(`一條規則最多貼 ${AUTO_REPLY_LIMITS.tagsPerRule} 個標籤`);
            return;
        }
        saveRule.mutate(
            { id: rule?.id, input: { name: name.trim(), keywords: list, match, messages, tagIds, enabled: rule?.enabled ?? true } },
            {
                onSuccess: () => {
                    toast.success(rule ? '已更新規則' : '已新增規則');
                    onClose();
                },
            },
        );
    };

    return (
        <Modal
            open
            title={rule ? '編輯關鍵字回覆' : '新增關鍵字回覆'}
            onCancel={onClose}
            width={{ xs: '100%', md: 720, lg: 960 }}
            footer={
                <Space wrap>
                    <Button autoInsertSpace={false} onClick={onClose}>取消</Button>
                    <Button type="primary" autoInsertSpace={false} htmlType="submit" form={FORM_ID} loading={saveRule.isPending}>
                        儲存
                    </Button>
                </Space>
            }
        >
            <form id={FORM_ID} onSubmit={submit} className="grid grid-cols-1 gap-4 md:grid-cols-[minmax(0,1fr)_280px] md:gap-6 pt-2">
                <Form layout="vertical" component={false}>
                    <div className="min-w-0 space-y-4">
                        <Card size="small" title="客人傳什麼">
                            <Form.Item
                                label={`關鍵字（最多 ${AUTO_REPLY_LIMITS.keywords} 個）`}
                                htmlFor="rule-keywords"
                                help="可以一次輸入好幾個，用逗號或頓號分開。"
                                style={{ marginBottom: 12 }}
                            >
                                <Input
                                    id="rule-keywords"
                                    value={draft}
                                    maxLength={AUTO_REPLY_LIMITS.keyword * 2}
                                    placeholder="輸入後按 Enter，例如：營業時間"
                                    onChange={(e) => setDraft(e.target.value)}
                                    onKeyDown={(e) => {
                                        if (e.key === 'Enter' && !e.nativeEvent.isComposing) {
                                            e.preventDefault();
                                            addDraft();
                                        }
                                    }}
                                    onBlur={() => draft.trim() && addDraft()}
                                    autoFocus
                                />
                            </Form.Item>
                            {keywords.length > 0 && (
                                <div className="mb-4 flex flex-wrap gap-1">
                                    {keywords.map((k) => (
                                        <Tag
                                            key={k}
                                            color="green"
                                            className="m-0"
                                            closable={{ 'aria-label': `移除關鍵字「${k}」` }}
                                            onClose={(e) => {
                                                e.preventDefault();
                                                setKeywords(keywords.filter((x) => x !== k));
                                            }}
                                        >
                                            {k}
                                        </Tag>
                                    ))}
                                </div>
                            )}

                            <div className="grid grid-cols-1 gap-x-4 sm:grid-cols-2">
                                <Form.Item
                                    label="怎樣算符合"
                                    htmlFor="rule-match"
                                    style={{ marginBottom: 16 }}
                                    help={match === 'Contains' ? '例如關鍵字「營業」，客人問「今天有營業嗎」也會回。' : '適合圖文選單的按鈕（按下去會傳固定的字）。'}
                                >
                                    <Select
                                        id="rule-match"
                                        value={match}
                                        onChange={(v: KeywordMatch) => setMatch(v)}
                                        options={[
                                            { value: 'Contains', label: '句子裡有這個字就算' },
                                            { value: 'Exact', label: '整句完全一樣才算' },
                                        ]}
                                    />
                                </Form.Item>
                                <Form.Item label="規則名稱（可以不填）" htmlFor="rule-name">
                                    <Input
                                        id="rule-name"
                                        value={name}
                                        maxLength={AUTO_REPLY_LIMITS.name}
                                        placeholder={keywords[0] ?? '不填就用第一個關鍵字'}
                                        onChange={(e) => setName(e.target.value)}
                                    />
                                </Form.Item>
                            </div>

                            <Form.Item label="符合時也貼上標籤（可以不選）" htmlFor="rule-tags" className="mb-0">
                                <TagPicker id="rule-tags" tags={tags} value={tagIds} onChange={setTagIds} placeholder="不貼標籤" />
                            </Form.Item>
                        </Card>

                        <Card size="small" title="回覆內容">
                            <MessageList accountId={accountId} value={messages} onChange={setMessages} />
                        </Card>
                    </div>
                </Form>
                <div className="min-w-0 space-y-2 md:sticky md:top-0 self-start">
                    <p className="m-0 text-sm font-medium">預覽</p>
                    <LinePreview accountName={accountName} messages={messages} />
                </div>
            </form>
        </Modal>
    );
}
