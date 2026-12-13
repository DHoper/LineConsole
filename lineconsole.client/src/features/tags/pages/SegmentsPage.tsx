import { Alert, Button, Card, Empty, Flex, Form, Grid, Input, Modal, Select, Space, Spin, Statistic, Tabs, Tag as AntTag, Tooltip, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ArrowDown, ArrowRight, ArrowUp, LayoutGrid, Pencil, Plus, RefreshCw, Trash2, UsersRound } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';

import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { formatDateTime, formatNumber } from '@/features/friends/utils/format';
import { useRichMenuList } from '@/features/richMenu/api/useRichMenuQuery';
import { errorMessageOf } from '@/libs/http/axiosClient';
import { toast } from '@/libs/ui/toast';

import {
    emptyConditions,
    type Segment,
    type SegmentConditions,
    type SegmentMenuRule,
    type SegmentMenuStatus,
    type Tag,
    useDeleteSegment,
    useSaveSegment,
    useSegmentMenuActions,
    useSegmentMenus,
    useSegmentPreview,
    useSegments,
    useTags,
} from '../api/tagsAPI';
import ConfirmDialog from '../components/ConfirmDialog';
import NoAccount from '../components/NoAccount';
import { TagPicker } from '../components/TagChip';

/**
 * 分眾：用標籤組合出「一群人」，例如「VIP 或常客」、「對優惠有興趣、還不是常客」。
 * 下面可以設定不同分眾看不同的圖文選單；之後的推播也會用分眾選對象。
 */
export default function SegmentsPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const { data: segments = [], isLoading } = useSegments(accountId);
    const { data: tags = [] } = useTags(accountId);
    const { data: menuStatus } = useSegmentMenus(accountId);
    const [editing, setEditing] = useState<Segment | 'new' | null>(null);
    const [deleting, setDeleting] = useState<Segment | null>(null);
    const remove = useDeleteSegment(accountId);

    if (!account) return <NoAccount title="分眾" />;

    const actionsOf = (s: Segment) => (
        <Space size={4}>
            <Tooltip title="編輯">
                <Button type="text" aria-label={`編輯「${s.name}」`} icon={<Pencil size={16} />} onClick={() => setEditing(s)} />
            </Tooltip>
            <Tooltip title={s.usedByMenuRule ? '下面的圖文選單規則還在用，先刪掉那條規則' : '刪除'}>
                <Button
                    type="text"
                    danger
                    aria-label={`刪除「${s.name}」`}
                    disabled={s.usedByMenuRule}
                    icon={<Trash2 size={16} />}
                    onClick={() => setDeleting(s)}
                />
            </Tooltip>
        </Space>
    );

    const columns: ColumnsType<Segment> = [
        { title: '名稱', key: 'name', render: (_, s) => <span className="font-medium">{s.name}</span> },
        { title: '條件', key: 'summary', render: (_, s) => <Typography.Text type="secondary">{s.summary}</Typography.Text> },
        { title: '符合人數', key: 'count', align: 'right', render: (_, s) => <span className="tabular-nums">{formatNumber(s.count)}</span> },
        { title: '', key: 'actions', align: 'right', width: 96, render: (_, s) => actionsOf(s) },
    ];

    const ruleCount = menuStatus?.rules.length ?? 0;

    return (
        <Page
            title="分眾"
            description={
                <>
                    用<Link to="/tags">標籤</Link>組合出一群人，給他們看不同的圖文選單。人數只算目前還在追蹤的好友，好友的標籤一變就自動重算。
                </>
            }
            extra={
                <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditing('new')}>
                    新增分眾
                </Button>
            }
        >
            <Tabs
                defaultActiveKey="segments"
                items={[
                    {
                        key: 'segments',
                        label: (
                            <span className="inline-flex items-center gap-1.5">
                                <UsersRound size={16} />
                                分眾列表
                                {segments.length > 0 && <AntTag className="!me-0">{segments.length}</AntTag>}
                            </span>
                        ),
                        children: (
                            <Card title="分眾列表">
                                <Typography.Paragraph type="secondary" className="!mb-3 text-sm">
                                    例如「VIP 或常客」、「對優惠有興趣、還不是常客」、「最近 7 天加入」。
                                </Typography.Paragraph>
                                <ResponsiveTable<Segment>
                                    rowKey="id"
                                    loading={isLoading}
                                    dataSource={segments}
                                    columns={columns}
                                    pagination={segments.length > 20 ? { pageSize: 20 } : false}
                                    locale={{
                                        emptyText: (
                                            <Empty className="py-6" description={<>還沒有分眾。{tags.length === 0 && '先到「標籤」新增幾個標籤，再回來組合。'}</>}>
                                                {tags.length === 0 ? (
                                                    <Link to="/tags">
                                                        <Button>去新增標籤</Button>
                                                    </Link>
                                                ) : (
                                                    <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditing('new')}>
                                                        新增分眾
                                                    </Button>
                                                )}
                                            </Empty>
                                        ),
                                    }}
                                    mobileCard={(s) => (
                                        <Card size="small">
                                            <Flex align="start" justify="space-between" gap={8}>
                                                <div className="min-w-0">
                                                    <div className="font-medium">{s.name}</div>
                                                    <div className="mt-1 text-sm text-gray-500">{s.summary}</div>
                                                </div>
                                                {actionsOf(s)}
                                            </Flex>
                                            <div className="mt-2 text-sm">
                                                符合 <span className="font-semibold tabular-nums">{formatNumber(s.count)}</span> 位
                                            </div>
                                        </Card>
                                    )}
                                />
                            </Card>
                        ),
                    },
                    {
                        key: 'menus',
                        label: (
                            <span className="inline-flex items-center gap-1.5">
                                <LayoutGrid size={16} />
                                分眾圖文選單
                                {ruleCount > 0 && <AntTag className="!me-0">{ruleCount}</AntTag>}
                            </span>
                        ),
                        children: <SegmentMenusCard accountId={accountId} segments={segments} />,
                    },
                ]}
            />

            {editing && <SegmentDialog accountId={accountId} tags={tags} segment={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}

            <ConfirmDialog
                open={!!deleting}
                title={`刪除分眾「${deleting?.name}」？`}
                pending={remove.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    remove.mutate(deleting.id, {
                        onSuccess: () => {
                            toast.success('已刪除分眾');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>只會刪掉這個條件組合，好友和標籤都不受影響。</p>
            </ConfirmDialog>
        </Page>
    );
}

/** 打字、勾選停一下才重算人數 */
function useDebounced<T>(value: T, ms = 400) {
    const [debounced, setDebounced] = useState(value);
    useEffect(() => {
        const t = setTimeout(() => setDebounced(value), ms);
        return () => clearTimeout(t);
    }, [value, ms]);
    return debounced;
}

type Group = 'allOf' | 'anyOf' | 'noneOf';
const GROUPS: { key: Group; label: string; hint: string }[] = [
    { key: 'anyOf', label: '有其中一個', hint: '選幾個標籤，好友有任何一個就算（例如 VIP 或常客）' },
    { key: 'allOf', label: '全部都要有', hint: '選的標籤好友每一個都要有' },
    { key: 'noneOf', label: '排除', hint: '有這些標籤的人不算（例如排除已經是常客的人）' },
];
const GROUP_NAMES: Record<Group, string> = { allOf: '全部都要有', anyOf: '有其中一個', noneOf: '排除' };

function SegmentDialog({ accountId, tags, segment, onClose }: { accountId: string; tags: Tag[]; segment: Segment | null; onClose: () => void }) {
    const [name, setName] = useState(segment?.name ?? '');
    const [conditions, setConditions] = useState<SegmentConditions>(() => ({ ...emptyConditions(), ...segment?.conditions }));
    const [daysText, setDaysText] = useState(segment?.conditions.followedWithinDays?.toString() ?? '');
    const save = useSaveSegment(accountId);

    const days = daysText.trim() === '' ? null : Number(daysText);
    const daysValid = days === null || (Number.isInteger(days) && days >= 1 && days <= 3650);
    const current = useMemo(() => ({ ...conditions, followedWithinDays: daysValid ? days : null }), [conditions, days, daysValid]);
    const debounced = useDebounced(current);
    const preview = useSegmentPreview(accountId, debounced, true);

    // 同一個標籤只能放在一組
    const disabledFor = (group: Group) => {
        const map: Record<string, string> = {};
        for (const other of GROUPS) {
            if (other.key === group) continue;
            for (const id of conditions[other.key]) map[id] = `已在「${GROUP_NAMES[other.key]}」`;
        }
        return map;
    };

    const submit = () => {
        if (!name.trim()) {
            toast.warning('請輸入分眾名稱');
            return;
        }
        if (!daysValid) {
            toast.warning('加入天數請填 1 到 3650');
            return;
        }
        save.mutate(
            { id: segment?.id, input: { name: name.trim(), conditions: current } },
            {
                onSuccess: () => {
                    toast.success(segment ? '已更新分眾' : '已新增分眾');
                    onClose();
                },
            },
        );
    };

    return (
        <Modal open title={segment ? '編輯分眾' : '新增分眾'} onCancel={onClose} footer={null} width={{ xs: '100%', md: 720 }} destroyOnHidden>
            <Form layout="vertical" onFinish={submit} className="pt-2">
                <Form.Item label="名稱" htmlFor="segment-name">
                    <Input id="segment-name" value={name} onChange={(e) => setName(e.target.value)} maxLength={50} showCount placeholder="例如：VIP 與常客" autoFocus />
                </Form.Item>

                <Card size="small" title="條件" className="!mb-4" extra={<Typography.Text type="secondary" className="text-xs">下面全部都要符合；沒填的不限制</Typography.Text>}>
                    {tags.length === 0 && <Alert type="info" showIcon className="!mb-3" title="還沒有標籤，只能用加入天數。" />}
                    {tags.length > 0 &&
                        GROUPS.map((g) => (
                            <Form.Item key={g.key} label={g.label} htmlFor={`segment-${g.key}`} extra={g.hint}>
                                <TagPicker
                                    id={`segment-${g.key}`}
                                    aria-label={g.label}
                                    tags={tags}
                                    value={conditions[g.key]}
                                    disabled={disabledFor(g.key)}
                                    onChange={(ids) => setConditions((c) => ({ ...c, [g.key]: ids }))}
                                />
                            </Form.Item>
                        ))}
                    <Form.Item
                        label="最近加入"
                        htmlFor="segment-days"
                        className="!mb-0"
                        validateStatus={daysValid ? undefined : 'error'}
                        help={daysValid ? undefined : '請填 1 到 3650'}
                    >
                        <Flex align="center" gap={8} wrap>
                            <Input
                                id="segment-days"
                                inputMode="numeric"
                                value={daysText}
                                onChange={(e) => setDaysText(e.target.value.replace(/[^\d]/g, ''))}
                                className="!w-24"
                                placeholder="不限"
                                aria-invalid={!daysValid}
                            />
                            <Typography.Text type="secondary">天內加入好友（含解除封鎖）</Typography.Text>
                        </Flex>
                    </Form.Item>
                </Card>

                <Card size="small" className="!mb-4 bg-gray-50 dark:bg-white/5" aria-live="polite">
                    {preview.isError ? (
                        <Alert type="error" showIcon title={errorMessageOf(preview.error) ?? '條件有問題，請檢查'} />
                    ) : !preview.data ? (
                        <Flex align="center" gap={8} className="text-gray-500">
                            <Spin size="small" />
                            計算中...
                        </Flex>
                    ) : (
                        <div className={preview.isFetching ? 'opacity-70 transition-opacity' : ''}>
                            <Statistic
                                title={
                                    <span className="inline-flex items-center gap-1.5">
                                        <UsersRound size={14} />
                                        目前符合
                                    </span>
                                }
                                value={preview.data.count}
                                formatter={(v) => formatNumber(Number(v))}
                                suffix="位好友"
                            />
                            <Typography.Paragraph type="secondary" className="!mt-1 !mb-0">
                                {preview.data.summary}
                            </Typography.Paragraph>
                            {preview.data.sample.length > 0 && (
                                <Typography.Paragraph type="secondary" className="!mt-2 !mb-0 text-xs">
                                    例如：{preview.data.sample.map((f) => f.displayName ?? '（未取得名稱）').join('、')}
                                    {preview.data.count > preview.data.sample.length && ' …'}
                                </Typography.Paragraph>
                            )}
                        </div>
                    )}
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

// ---------- 依分眾顯示不同圖文選單 ----------

function SegmentMenusCard({ accountId, segments }: { accountId: string; segments: Segment[] }) {
    const { data: status, isLoading } = useSegmentMenus(accountId);
    const actions = useSegmentMenuActions(accountId);
    const [adding, setAdding] = useState(false);
    const [deleting, setDeleting] = useState<string | null>(null);
    const rules = status?.rules ?? [];

    const move = (index: number, delta: number) => {
        const ids = rules.map((r) => r.id);
        const [id] = ids.splice(index, 1);
        ids.splice(index + delta, 0, id);
        actions.reorder.mutate(ids, { onSuccess: () => toast.success('已調整順序，正在重新套用') });
    };

    const order = (i: number) => (
        <span className="inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-gray-100 text-xs font-medium tabular-nums dark:bg-white/10">{i + 1}</span>
    );
    const ruleText = (r: SegmentMenuRule) => (
        <div className="flex min-w-0 flex-wrap items-center gap-2 text-sm">
            <span className="font-medium">{r.segmentName}</span>
            <span className="text-gray-500">（{formatNumber(r.segmentCount)} 位）</span>
            <ArrowRight size={16} className="shrink-0 text-gray-400" aria-label="看到" />
            <span className="font-medium">{r.richMenuName}</span>
        </div>
    );
    const applied = (r: SegmentMenuRule) => <span className="text-xs text-gray-500">{formatNumber(r.applied)} 位正在看這個選單</span>;
    const actionsOf = (i: number) => (
        <Space size={4}>
            <Tooltip title="往上移">
                <Button type="text" aria-label="往上移" icon={<ArrowUp size={16} />} disabled={i === 0 || actions.reorder.isPending} onClick={() => move(i, -1)} />
            </Tooltip>
            <Tooltip title="往下移">
                <Button
                    type="text"
                    aria-label="往下移"
                    icon={<ArrowDown size={16} />}
                    disabled={i === rules.length - 1 || actions.reorder.isPending}
                    onClick={() => move(i, 1)}
                />
            </Tooltip>
            <Tooltip title="刪除">
                <Button type="text" danger aria-label="刪除規則" icon={<Trash2 size={16} />} onClick={() => setDeleting(rules[i].id)} />
            </Tooltip>
        </Space>
    );

    const columns: ColumnsType<SegmentMenuRule> = [
        { title: '順序', key: 'order', width: 64, render: (_, __, i) => order(i) },
        { title: '符合這個分眾 → 看到這個選單', key: 'rule', render: (_, r) => ruleText(r) },
        { title: '正在看', key: 'applied', render: (_, r) => applied(r) },
        { title: '', key: 'actions', align: 'right', width: 132, render: (_, __, i) => actionsOf(i) },
    ];

    return (
        <Card
            title="依分眾顯示不同圖文選單"
            extra={
                <Button icon={<Plus size={16} />} disabled={segments.length === 0} onClick={() => setAdding(true)}>
                    新增規則
                </Button>
            }
        >
            <div className="space-y-4">
                <Alert
                    type="info"
                    showIcon
                    title="好友符合某個分眾，就看到指定的選單；同時符合好幾條，用排在最上面的。都不符合的人看預設選單（含排程切換）。好友的標籤變了，系統會自動幫他換選單。"
                />
                <ResponsiveTable<SegmentMenuRule>
                    rowKey="id"
                    loading={isLoading}
                    dataSource={rules}
                    columns={columns}
                    pagination={false}
                    locale={{
                        emptyText: (
                            <Empty className="py-6" description={segments.length === 0 ? '先新增分眾，才能設定。' : '還沒有規則：所有好友都看預設選單。'}>
                                {segments.length > 0 && (
                                    <Button type="primary" icon={<Plus size={16} />} onClick={() => setAdding(true)}>
                                        新增規則
                                    </Button>
                                )}
                            </Empty>
                        ),
                    }}
                    mobileCard={(r, i) => (
                        <Card size="small">
                            <Flex align="start" gap={8}>
                                {order(i)}
                                <div className="min-w-0 flex-1 space-y-1">
                                    {ruleText(r)}
                                    {applied(r)}
                                </div>
                            </Flex>
                            <Flex justify="end" className="mt-2">
                                {actionsOf(i)}
                            </Flex>
                        </Card>
                    )}
                />

                {status && <SyncStatus status={status} pending={actions.sync.isPending} onSync={() => actions.sync.mutate(undefined, { onSuccess: () => toast.success('開始重新套用') })} />}
            </div>

            {adding && <AddMenuRuleDialog accountId={accountId} segments={segments} onClose={() => setAdding(false)} />}

            <ConfirmDialog
                open={!!deleting}
                title="刪除這條規則？"
                pending={actions.remove.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    actions.remove.mutate(deleting, {
                        onSuccess: () => {
                            toast.success('已刪除規則，正在重新套用');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>這群人會改看下一條符合的規則；都不符合就回到預設選單。</p>
            </ConfirmDialog>
        </Card>
    );
}

function SyncStatus({ status, pending, onSync }: { status: SegmentMenuStatus; pending: boolean; onSync: () => void }) {
    const job = status.lastSync;
    const p = status.progress;
    const running = job?.status === 'pending' || job?.status === 'running';
    const isMobile = Grid.useBreakpoint().md === false;

    let type: 'info' | 'success' | 'error' = 'info';
    let text: React.ReactNode = '還沒有套用過。';
    if (running) {
        text = (
            <span className="inline-flex flex-wrap items-center gap-2">
                <Spin size="small" />
                正在套用到 LINE…{p && `已處理 ${formatNumber(p.linked + p.unlinked + p.unchanged)} / ${formatNumber(p.following)} 位`}
            </span>
        );
    } else if (job?.status === 'succeeded') {
        type = 'success';
        text = `上次套用：${formatDateTime(job.completedAt)}${p ? `・換選單 ${formatNumber(p.linked)} 位、回到預設 ${formatNumber(p.unlinked)} 位、不用變 ${formatNumber(p.unchanged)} 位` : ''}`;
    } else if (job?.status === 'failed') {
        type = 'error';
        text = `上次套用失敗：${job.lastError ?? '原因不明'}。可以按「重新套用」再試一次。`;
    }

    const button = (
        <Button size="small" icon={<RefreshCw size={14} />} disabled={running || pending} loading={pending} onClick={onSync}>
            重新套用
        </Button>
    );
    // 手機上按鈕放到文字下面，文字才不會被擠成一長條
    return (
        <Alert
            type={type}
            showIcon={!running}
            title={
                isMobile ? (
                    <div className="space-y-2">
                        <div>{text}</div>
                        {button}
                    </div>
                ) : (
                    text
                )
            }
            action={isMobile ? undefined : button}
        />
    );
}

function AddMenuRuleDialog({ accountId, segments, onClose }: { accountId: string; segments: Segment[]; onClose: () => void }) {
    const [segmentId, setSegmentId] = useState('');
    const [richMenuId, setRichMenuId] = useState('');
    const { data: menus, isLoading } = useRichMenuList(accountId);
    const menuList = menus?.data ?? [];
    const { create } = useSegmentMenuActions(accountId);

    const submit = () => {
        if (!segmentId || !richMenuId) {
            toast.warning('請選擇分眾和圖文選單');
            return;
        }
        create.mutate(
            { segmentId, richMenuId },
            {
                onSuccess: () => {
                    toast.success('已新增規則，正在套用到 LINE');
                    onClose();
                },
            },
        );
    };

    return (
        <Modal open title="新增圖文選單規則" onCancel={onClose} footer={null} width={{ xs: '100%', sm: 480 }} destroyOnHidden>
            <Form layout="vertical" onFinish={submit} className="pt-2">
                <Form.Item label="符合這個分眾的好友">
                    <Select
                        value={segmentId || undefined}
                        onChange={setSegmentId}
                        aria-label="分眾"
                        placeholder="選擇分眾"
                        options={segments.map((s) => ({ value: s.id, label: `${s.name}（${formatNumber(s.count)} 位）` }))}
                    />
                </Form.Item>
                <Form.Item
                    label="就看到這個圖文選單"
                    help={
                        !isLoading && menuList.length === 0 ? (
                            <>
                                還沒有圖文選單，先到<Link to="/rich-menu">圖文選單</Link>建立一個。
                            </>
                        ) : undefined
                    }
                >
                    <Select
                        value={richMenuId || undefined}
                        onChange={setRichMenuId}
                        disabled={isLoading}
                        loading={isLoading}
                        aria-label="圖文選單"
                        placeholder={isLoading ? '載入中...' : '選擇圖文選單'}
                        options={menuList.map((m) => ({ value: m.richMenuId, label: `${m.name}${m.selected ? '（目前的預設）' : ''}` }))}
                    />
                </Form.Item>
                <Alert type="info" showIcon className="!mb-4" title="新的規則排在最後面。儲存後系統會在背景把選單套用到符合的好友，人多的話要等一下。" />
                <Flex justify="end" gap={8} wrap>
                    <Button autoInsertSpace={false} onClick={onClose}>
                        取消
                    </Button>
                    <Button autoInsertSpace={false} type="primary" htmlType="submit" loading={create.isPending}>
                        儲存
                    </Button>
                </Flex>
            </Form>
        </Modal>
    );
}
