import { Alert, Button, Card, Descriptions, Empty, Flex, Form, Input, Radio, Select, Skeleton, Spin, Statistic, Switch, Typography } from 'antd';
import { ArrowLeft, Copy, FlaskConical, Image as ImageIcon, LayoutTemplate, Save, Send, Trash2, Type, XCircle } from 'lucide-react';
import { type ReactNode, useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';

import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { FeatureNotice, LineCostTag } from '@/features/accounts/components/LineFeature';
import { useFeatureStatus } from '@/features/accounts/lib/useLineFeatures';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { formatDateTime, formatNumber } from '@/features/friends/utils/format';
import { useSegments, useTags } from '@/features/tags/api/tagsAPI';
import ConfirmDialog from '@/features/tags/components/ConfirmDialog';
import NoAccount from '@/features/tags/components/NoAccount';
import { TagChip } from '@/features/tags/components/TagChip';
import { toast } from '@/libs/ui/toast';

import {
    type Broadcast,
    type BroadcastDetail,
    LIMITS,
    type MessageItem,
    type MessageKind,
    newMessage,
    type SaveBroadcastInput,
    useAudienceEstimate,
    useBroadcast,
    useBroadcastActions,
    useMessageQuota,
} from '../api/broadcastsAPI';
import BroadcastStatusBadge from '../components/BroadcastStatusBadge';
import { audienceText, clickRate } from '../components/broadcastText';
import LinePreview from '../components/LinePreview';
import MessageEditor from '../components/MessageEditor';
import SendDialog from '../components/SendDialog';
import TestSendDialog from '../components/TestSendDialog';

/** 一則推播：草稿就是編輯器；預約、發送中、已發送就是結果頁 */
export default function BroadcastPage() {
    const { id } = useParams();
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const { data, isLoading, isError } = useBroadcast(accountId, id);

    if (!account) return <NoAccount title="推播訊息" />;
    if (isLoading)
        return (
            <Shell title="推播訊息">
                <Card>
                    <Skeleton active paragraph={{ rows: 6 }} />
                </Card>
            </Shell>
        );
    if (isError || !data)
        return (
            <Shell title="推播訊息">
                <Card>
                    <Empty className="py-6" description="找不到這則推播，可能已經被刪除，或是屬於另一個官方帳號。">
                        <Link to="/broadcasts">
                            <Button type="primary">推播列表</Button>
                        </Link>
                    </Empty>
                </Card>
            </Shell>
        );

    return data.broadcast.status === 'Draft' ? (
        <BroadcastEditor key={data.broadcast.id} accountId={accountId} accountName={account.channelName} broadcast={data.broadcast} />
    ) : (
        <BroadcastResult accountId={accountId} accountName={account.channelName} detail={data} />
    );
}

function BackLink() {
    return (
        <Link to="/broadcasts" className="inline-flex items-center gap-1 text-sm !text-black/45 hover:!text-black/85 dark:!text-white/45 dark:hover:!text-white/85">
            <ArrowLeft size={16} />
            推播列表
        </Link>
    );
}

/** 推播的單頁外框：上面一個「回列表」連結，再來是共用的 Page */
function Shell({ title, description, extra, children }: { title: ReactNode; description?: ReactNode; extra?: ReactNode; children: ReactNode }) {
    return (
        <div className="mx-auto w-full max-w-7xl space-y-2">
            <BackLink />
            <Page title={title} description={description} extra={extra} width="wide">
                {children}
            </Page>
        </div>
    );
}

/** 電腦上左邊內容、右邊手機預覽；手機上上下排 */
function TwoColumns({ main, side }: { main: ReactNode; side: ReactNode }) {
    return (
        <div className="grid grid-cols-1 gap-4 md:gap-6 lg:grid-cols-[minmax(0,1fr)_360px]">
            <div className="min-w-0 space-y-4 md:space-y-6">{main}</div>
            <div className="min-w-0 self-start lg:sticky lg:top-6">{side}</div>
        </div>
    );
}

// ---------- 編輯器（草稿） ----------

const toInput = (b: Broadcast): SaveBroadcastInput => ({
    name: b.name,
    audience: b.audience,
    segmentId: b.segmentId,
    messages: b.messages,
    trackClicks: b.trackClicks,
    clickTagId: b.clickTag?.id ?? null,
});

const NO_TAG = 'none';

const ADD_BUTTONS: { type: MessageKind; label: string; icon: typeof Type }[] = [
    { type: 'text', label: '文字', icon: Type },
    { type: 'image', label: '圖片', icon: ImageIcon },
    { type: 'buttons', label: '按鈕卡片', icon: LayoutTemplate },
];

function BroadcastEditor({ accountId, accountName, broadcast }: { accountId: string; accountName: string; broadcast: Broadcast }) {
    const navigate = useNavigate();
    const [form, setForm] = useState<SaveBroadcastInput>(() => toInput(broadcast));
    const [saved, setSaved] = useState(() => JSON.stringify(toInput(broadcast)));
    const [dialog, setDialog] = useState<'send' | 'test' | 'delete' | null>(null);
    const { data: segments = [] } = useSegments(accountId);
    const { data: tags = [] } = useTags(accountId);
    const { data: estimate } = useAudienceEstimate(accountId, form.audience, form.segmentId);
    const { data: quota } = useMessageQuota(accountId);
    const actions = useBroadcastActions(accountId);
    const dirty = JSON.stringify(form) !== saved;
    const sendStatus = useFeatureStatus('broadcast');
    const quotaLocked = sendStatus?.state === 'locked';

    // 有沒存的修改時，關分頁或重新整理先問一下
    useEffect(() => {
        if (!dirty) return;
        const warn = (e: BeforeUnloadEvent) => e.preventDefault();
        window.addEventListener('beforeunload', warn);
        return () => window.removeEventListener('beforeunload', warn);
    }, [dirty]);

    const set = (patch: Partial<SaveBroadcastInput>) => setForm((f) => ({ ...f, ...patch }));
    const setMessages = (fn: (list: MessageItem[]) => MessageItem[]) => setForm((f) => ({ ...f, messages: fn(f.messages) }));

    const save = async () => {
        const snapshot = JSON.stringify(form);
        await actions.save.mutateAsync({ id: broadcast.id, input: form });
        setSaved(snapshot);
    };

    const send = async (scheduledAt: string | null) => {
        try {
            if (dirty) await save();
            await actions.schedule.mutateAsync({ id: broadcast.id, scheduledAt });
            toast.success(scheduledAt ? `已預約在 ${formatDateTime(scheduledAt)} 發送` : '開始發送了，幾秒鐘後就會看到結果');
            setDialog(null);
        } catch {
            // 錯誤訊息已經跳出通知（例如訊息格式不對、預約時間已過）
        }
    };

    const audienceLabel = form.audience === 'All' ? '全部好友' : `分眾「${segments.find((s) => s.id === form.segmentId)?.name ?? '—'}」`;
    const canSend = form.messages.length > 0 && (form.audience === 'All' || !!form.segmentId);

    return (
        <Shell
            title={
                <Flex wrap align="center" gap={8}>
                    編輯推播
                    <BroadcastStatusBadge broadcast={broadcast} />
                    {dirty && (
                        <Typography.Text type="warning" className="text-xs font-normal">
                            有修改還沒儲存
                        </Typography.Text>
                    )}
                </Flex>
            }
            description="寫好內容、選好對象，右邊可以看到好友收到的樣子。先「測試發送」給自己看看，再正式發送。"
            extra={
                <>
                    <Button danger type="text" icon={<Trash2 size={16} />} onClick={() => setDialog('delete')}>
                        刪除
                    </Button>
                    <Button
                        icon={<Save size={16} />}
                        loading={actions.save.isPending}
                        disabled={!dirty}
                        onClick={() => save().then(() => toast.success('已儲存草稿'), () => undefined)}
                    >
                        儲存草稿
                    </Button>
                    <LineCostTag cost="line" />
                    <Button icon={<FlaskConical size={16} />} disabled={form.messages.length === 0 || quotaLocked} onClick={() => setDialog('test')}>
                        測試發送
                    </Button>
                    <Button type="primary" icon={<Send size={16} />} disabled={!canSend || quotaLocked} onClick={() => setDialog('send')}>
                        發送…
                    </Button>
                </>
            }
        >
            <FeatureNotice status={sendStatus} />
            <TwoColumns
                main={
                    <>
                        <Card title="基本設定">
                            <Form layout="vertical" component="div" className="[&_.ant-form-item:last-child]:mb-0">
                                <Form.Item label="名稱（只有你和同事看得到）" htmlFor="broadcast-name">
                                    <Input id="broadcast-name" maxLength={100} placeholder="例如：週末優惠" value={form.name} onChange={(e) => set({ name: e.target.value })} />
                                </Form.Item>

                                <Form.Item
                                    label="發給誰"
                                    extra={
                                        estimate && (
                                            <span>
                                                目前{estimate.approximate ? '大約' : ''}{' '}
                                                <span className="font-medium text-black/85 dark:text-white/85 tabular-nums">{formatNumber(estimate.count)}</span> 位
                                                {form.audience === 'Segment' && `：${estimate.summary}`}
                                                {form.audience === 'All' && '（以名單上追蹤中的好友估計，實際以 LINE 為準）'}
                                            </span>
                                        )
                                    }
                                >
                                    <Flex wrap align="center" gap={8}>
                                        <Radio.Group
                                            aria-label="發給誰"
                                            optionType="button"
                                            buttonStyle="solid"
                                            value={form.audience}
                                            onChange={(e) => set({ audience: e.target.value })}
                                            options={[
                                                { value: 'All', label: '全部好友' },
                                                { value: 'Segment', label: '某個分眾' },
                                            ]}
                                        />
                                        {form.audience === 'Segment' &&
                                            (segments.length === 0 ? (
                                                <Typography.Text type="secondary">
                                                    還沒有分眾，先到
                                                    <Link to="/segments" className="mx-1 underline underline-offset-2">
                                                        分眾
                                                    </Link>
                                                    建一個。
                                                </Typography.Text>
                                            ) : (
                                                <Select
                                                    aria-label="選擇分眾"
                                                    className="w-full sm:w-64"
                                                    placeholder="選擇分眾"
                                                    value={form.segmentId ?? undefined}
                                                    onChange={(v) => set({ segmentId: v })}
                                                    options={segments.map((s) => ({ value: s.id, label: `${s.name}（${formatNumber(s.count)} 位）` }))}
                                                />
                                            ))}
                                    </Flex>
                                </Form.Item>

                                <Form.Item>
                                    <Flex justify="space-between" align="start" gap={16}>
                                        <div>
                                            <label htmlFor="track-clicks" className="font-medium">
                                                追蹤點擊
                                            </label>
                                            <Typography.Text type="secondary" className="block text-xs mt-0.5">
                                                把訊息裡的網址換成短網址，算出有多少人點。好友點了一樣會打開原本的網址。
                                            </Typography.Text>
                                        </div>
                                        <Switch
                                            id="track-clicks"
                                            checked={form.trackClicks}
                                            onChange={(v) => set({ trackClicks: v, clickTagId: v ? form.clickTagId : null })}
                                        />
                                    </Flex>
                                </Form.Item>

                                {form.trackClicks && (
                                    <Form.Item
                                        label="點了連結的人，自動貼上標籤（可以不選）"
                                        htmlFor="click-tag"
                                        extra={
                                            form.clickTagId
                                                ? `每位好友會拿到自己的連結，才知道是誰點的（費用一樣，一人算 1 則）。${
                                                    form.audience === 'All' ? '發給全部好友時，只會發給名單上追蹤中的好友。' : ''
                                                }之後可以用這個標籤做分眾，再發一次給有興趣的人。`
                                                : '例如選「對優惠有興趣」，之後就能只推給點過的人。'
                                        }
                                    >
                                        <Select
                                            id="click-tag"
                                            className="w-full sm:w-72"
                                            value={form.clickTagId ?? NO_TAG}
                                            onChange={(v) => set({ clickTagId: v === NO_TAG ? null : v })}
                                            options={[{ value: NO_TAG, label: '不貼標籤（只算點擊次數）' }, ...tags.map((t) => ({ value: t.id, label: t.name }))]}
                                        />
                                    </Form.Item>
                                )}
                            </Form>
                        </Card>

                        <Card
                            title="訊息內容"
                            extra={
                                <Typography.Text type="secondary" className="text-xs">
                                    {form.messages.length} / {LIMITS.messages} 則（一起送出，算 1 則的費用）
                                </Typography.Text>
                            }
                            styles={{ header: { flexWrap: 'wrap', rowGap: 4, paddingBlock: 8 } }}
                        >
                            <div className="space-y-3">
                                {form.messages.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="還沒有內容，從下面選一種加進來。" />}
                                {form.messages.map((m, i) => (
                                    <MessageEditor
                                        key={i}
                                        accountId={accountId}
                                        index={i}
                                        total={form.messages.length}
                                        value={m}
                                        onChange={(v) => setMessages((list) => list.map((x, k) => (k === i ? v : x)))}
                                        onMove={(d) =>
                                            setMessages((list) => {
                                                const next = [...list];
                                                [next[i], next[i + d]] = [next[i + d], next[i]];
                                                return next;
                                            })
                                        }
                                        onRemove={() => setMessages((list) => list.filter((_, k) => k !== i))}
                                    />
                                ))}
                                {form.messages.length < LIMITS.messages && (
                                    <Flex wrap align="center" gap={8} className="rounded-lg border border-dashed border-black/15 dark:border-white/20 p-3">
                                        <Typography.Text type="secondary" className="mr-1">
                                            加一則：
                                        </Typography.Text>
                                        {ADD_BUTTONS.map(({ type, label, icon: Icon }) => (
                                            <Button key={type} icon={<Icon size={16} />} onClick={() => setMessages((list) => [...list, newMessage(type)])}>
                                                {label}
                                            </Button>
                                        ))}
                                    </Flex>
                                )}
                            </div>
                        </Card>
                    </>
                }
                side={
                    <Card title="預覽" size="small">
                        <LinePreview accountName={accountName} messages={form.messages} />
                    </Card>
                }
            />

            {dialog === 'send' && (
                <SendDialog
                    open
                    audienceLabel={audienceLabel}
                    estimate={estimate ?? undefined}
                    quota={quota ?? undefined}
                    pending={actions.save.isPending || actions.schedule.isPending}
                    onCancel={() => setDialog(null)}
                    onConfirm={send}
                />
            )}
            {dialog === 'test' && <TestSendDialog accountId={accountId} messages={form.messages} onClose={() => setDialog(null)} />}
            <ConfirmDialog
                open={dialog === 'delete'}
                title={`刪除「${form.name || broadcast.name}」？`}
                pending={actions.remove.isPending}
                onCancel={() => setDialog(null)}
                onConfirm={() =>
                    actions.remove.mutate(broadcast.id, {
                        onSuccess: () => {
                            toast.success('已刪除草稿');
                            navigate('/broadcasts');
                        },
                    })
                }
            >
                <p>草稿還沒發出去，刪掉不會影響好友。</p>
            </ConfirmDialog>
        </Shell>
    );
}

// ---------- 結果頁（預約、發送中、已發送） ----------

function BroadcastResult({ accountId, accountName, detail }: { accountId: string; accountName: string; detail: BroadcastDetail }) {
    const navigate = useNavigate();
    const b = detail.broadcast;
    const actions = useBroadcastActions(accountId);
    const [dialog, setDialog] = useState<'cancel' | 'delete' | null>(null);

    const duplicate = () =>
        actions.duplicate.mutate(b.id, {
            onSuccess: (res) => {
                toast.success('已複製成新的草稿');
                if (res.data) navigate(`/broadcasts/${res.data.id}`);
            },
        });

    const linkColumns = [
        {
            title: '網址',
            key: 'url',
            render: (_: unknown, l: LinkRow) => (
                <div className="min-w-0 max-w-[28rem]">
                    <a href={l.url} target="_blank" rel="noreferrer noopener" className="block truncate">
                        {l.url}
                    </a>
                    <Typography.Text type="secondary" className="text-xs break-all">
                        {l.shortUrl}
                    </Typography.Text>
                </div>
            ),
        },
        { title: '點擊', key: 'clicks', align: 'right' as const, render: (_: unknown, l: LinkRow) => <span className="tabular-nums">{formatNumber(l.clicks)}</span> },
        ...(b.clickTag
            ? [{ title: '人數', key: 'clickers', align: 'right' as const, render: (_: unknown, l: LinkRow) => <span className="tabular-nums">{formatNumber(l.clickers)}</span> }]
            : []),
        {
            title: '最後一次',
            key: 'last',
            render: (_: unknown, l: LinkRow) => (
                <Typography.Text type="secondary" className="whitespace-nowrap">
                    {formatDateTime(l.lastClickedAt)}
                </Typography.Text>
            ),
        },
    ];

    return (
        <Shell
            title={
                <Flex wrap align="center" gap={8} className="min-w-0">
                    <span className="min-w-0 break-words">{b.name}</span>
                    <BroadcastStatusBadge broadcast={b} />
                </Flex>
            }
            extra={
                <>
                    {b.status === 'Scheduled' && (
                        <Button icon={<XCircle size={16} />} onClick={() => setDialog('cancel')}>
                            取消預約
                        </Button>
                    )}
                    <Button icon={<Copy size={16} />} loading={actions.duplicate.isPending} onClick={duplicate}>
                        複製成新草稿
                    </Button>
                    {(b.status === 'Sent' || b.status === 'Failed') && (
                        <Button danger type="text" icon={<Trash2 size={16} />} onClick={() => setDialog('delete')}>
                            刪除紀錄
                        </Button>
                    )}
                </>
            }
        >
            <TwoColumns
                main={
                    <>
                        {b.status === 'Scheduled' && (
                            <Alert
                                type="info"
                                showIcon
                                title={
                                    <>
                                        會在 <span className="font-medium">{formatDateTime(b.scheduledAt)}</span> 自動發送給{audienceText(b)}。要修改內容，請先「取消預約」（會變回草稿）。
                                    </>
                                }
                            />
                        )}
                        {b.status === 'Sending' && (
                            <Alert
                                type="info"
                                showIcon
                                icon={<Spin size="small" />}
                                title={
                                    <>
                                        正在發送{detail.batches > 1 && `（第 ${detail.batchesDone} / ${detail.batches} 批，每批最多 500 位）`}
                                        {b.lastError && `：${b.lastError}`}
                                    </>
                                }
                            />
                        )}
                        {b.lastError && b.status !== 'Sending' && (
                            <Alert
                                type={b.status === 'Failed' ? 'error' : 'warning'}
                                showIcon
                                title={
                                    <>
                                        {b.status === 'Failed' ? '沒有發送成功：' : `有 ${formatNumber(b.failedCount)} 位沒送到：`}
                                        {b.lastError}
                                    </>
                                }
                            />
                        )}

                        {b.status !== 'Scheduled' && (
                            <div className="grid grid-cols-2 xl:grid-cols-4 gap-3 md:gap-4">
                                <Stat label="收件人" value={b.recipientCount} note={b.audience === 'All' ? '名單上的追蹤中好友' : '發送當下符合分眾的人'} />
                                <Stat label="已送出" value={b.sentCount} color="#05A046" />
                                <Stat label="沒送出" value={b.failedCount} color={b.failedCount > 0 ? '#cf1322' : undefined} />
                                <Stat
                                    label="點擊"
                                    value={b.trackClicks ? b.clicks : null}
                                    note={
                                        !b.trackClicks
                                            ? '這則沒有追蹤點擊'
                                            : b.clickers > 0
                                                ? `${formatNumber(b.clickers)} 位點過（${clickRate(b.clickers, b.sentCount)}）`
                                                : `點擊率 ${clickRate(b.clicks, b.sentCount)}`
                                    }
                                />
                            </div>
                        )}

                        <Card title="發送資訊">
                            <Descriptions
                                column={1}
                                size="small"
                                styles={{ label: { width: '6rem' } }}
                                items={[
                                    { key: 'audience', label: '對象', children: audienceText(b) },
                                    ...(b.clickTag
                                        ? [
                                            {
                                                key: 'tag',
                                                label: '點了就貼',
                                                children: (
                                                    <Flex wrap align="center" gap={8}>
                                                        <TagChip tag={b.clickTag} />
                                                        {b.clickers > 0 && (
                                                            <Link to={`/friends?tag=${b.clickTag.id}`} className="text-xs underline underline-offset-2">
                                                                看有這個標籤的好友
                                                            </Link>
                                                        )}
                                                    </Flex>
                                                ),
                                            },
                                        ]
                                        : []),
                                    {
                                        key: 'created',
                                        label: '建立',
                                        children: (
                                            <>
                                                {formatDateTime(b.createdAt)}
                                                {b.createdBy && `・${b.createdBy}`}
                                            </>
                                        ),
                                    },
                                    {
                                        key: 'start',
                                        label: b.status === 'Scheduled' ? '預約時間' : '開始發送',
                                        children: formatDateTime(b.status === 'Scheduled' ? b.scheduledAt : b.startedAt),
                                    },
                                    ...(b.completedAt ? [{ key: 'done', label: '完成', children: formatDateTime(b.completedAt) }] : []),
                                ]}
                            />
                        </Card>

                        {b.trackClicks && b.status !== 'Scheduled' && (
                            <Card title="連結點擊">
                                <Typography.Paragraph type="secondary" className="text-sm">
                                    好友每點一次算一次（同一個人點兩次算兩次）；LINE 產生網址預覽時的讀取不算。
                                    {b.clickTag && '「人數」是點過的人（同一個人只算一位；好友把訊息轉傳給別人，別人點了也算在原本那位身上）。'}
                                </Typography.Paragraph>
                                <ResponsiveTable<LinkRow>
                                    rowKey="shortUrl"
                                    size="small"
                                    columns={linkColumns}
                                    dataSource={detail.links}
                                    pagination={false}
                                    locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="這則推播裡沒有網址。" /> }}
                                    mobileCard={(l) => (
                                        <Card size="small">
                                            <a href={l.url} target="_blank" rel="noreferrer noopener" className="block truncate">
                                                {l.url}
                                            </a>
                                            <Typography.Text type="secondary" className="text-xs break-all">
                                                {l.shortUrl}
                                            </Typography.Text>
                                            <Flex wrap gap={16} className="mt-2 text-sm">
                                                <span>
                                                    點擊 <span className="font-medium tabular-nums">{formatNumber(l.clicks)}</span>
                                                </span>
                                                {b.clickTag && (
                                                    <span>
                                                        人數 <span className="font-medium tabular-nums">{formatNumber(l.clickers)}</span>
                                                    </span>
                                                )}
                                                <Typography.Text type="secondary">最後一次 {formatDateTime(l.lastClickedAt)}</Typography.Text>
                                            </Flex>
                                        </Card>
                                    )}
                                />
                            </Card>
                        )}
                    </>
                }
                side={
                    <Card title="內容" size="small">
                        <LinePreview accountName={accountName} messages={b.messages} />
                    </Card>
                }
            />

            <ConfirmDialog
                open={dialog === 'cancel'}
                title="取消預約？"
                confirmText="取消預約"
                pending={actions.cancel.isPending}
                onCancel={() => setDialog(null)}
                onConfirm={() =>
                    actions.cancel.mutate(b.id, {
                        onSuccess: () => {
                            toast.success('已取消預約，變回草稿');
                            setDialog(null);
                        },
                        onError: () => setDialog(null),
                    })
                }
            >
                <p>這則推播會變回草稿，不會發送。之後可以修改再重新預約。</p>
            </ConfirmDialog>
            <ConfirmDialog
                open={dialog === 'delete'}
                title={`刪除「${b.name}」的紀錄？`}
                pending={actions.remove.isPending}
                onCancel={() => setDialog(null)}
                onConfirm={() =>
                    actions.remove.mutate(b.id, {
                        onSuccess: () => {
                            toast.success('已刪除');
                            navigate('/broadcasts');
                        },
                    })
                }
            >
                <p>好友已經收到的訊息不會被收回，只是這裡的紀錄和點擊數據會一起刪掉，追蹤連結也會失效。</p>
            </ConfirmDialog>
        </Shell>
    );
}

type LinkRow = BroadcastDetail['links'][number];

function Stat({ label, value, note, color }: { label: string; value: number | null; note?: string; color?: string }) {
    return (
        <Card size="small" className="h-full">
            <Statistic
                title={label}
                value={value ?? '—'}
                formatter={(v) => (value == null ? '—' : formatNumber(Number(v)))}
                styles={{ content: { fontSize: 26, fontWeight: 600, color } }}
            />
            {note && (
                <Typography.Text type="secondary" className="block text-xs mt-1">
                    {note}
                </Typography.Text>
            )}
        </Card>
    );
}
