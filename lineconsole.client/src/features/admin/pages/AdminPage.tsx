import { Alert, Button, Card, Col, Flex, Form, Input, Modal, Row, Statistic, Tabs, Tag, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { Ban, Copy, RotateCcw, Send, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Navigate } from 'react-router-dom';

import InviteLinkResult from '@/components/InviteLinkResult';
import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { useAuth } from '@/features/auth/stores/useAuth';
import { toast } from '@/libs/ui/toast';

import {
    type AdminUser,
    type AdminWorkspace,
    type PlatformInvitation,
    type PlatformInvitationStatus,
    useAdminOverview,
    useAdminUsers,
    useAdminWorkspaces,
    useDisableWorkspace,
    useEnableWorkspace,
    useInvitePlatform,
    usePlatformInvitations,
    useRevokePlatformInvitation,
} from '../api/adminAPI';

const dateFormat = new Intl.DateTimeFormat('zh-TW', { year: 'numeric', month: '2-digit', day: '2-digit' });
const dateTimeFormat = new Intl.DateTimeFormat('zh-TW', { month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' });
const fmtDate = (s: string | null) => (s ? dateFormat.format(new Date(s)) : '—');
const fmtTime = (s: string | null) => (s ? dateTimeFormat.format(new Date(s)) : '還沒有');

const statusTag: Record<PlatformInvitationStatus, { color: string; label: string }> = {
    pending: { color: 'blue', label: '等對方註冊' },
    accepted: { color: 'green', label: '已註冊' },
    expired: { color: 'default', label: '過期' },
    revoked: { color: 'default', label: '已取消' },
};

/** 平台管理：只有 LineConsole 自己（平台管理員）看得到。只看數量，看不到店家的好友和訊息內容 */
export default function AdminPage() {
    const { user } = useAuth();
    if (user && user.role !== 'Admin') return <Navigate to="/dashboard" replace />;

    return (
        <Page
            title="平台管理"
            description="管理 LineConsole 的店家和使用者。這裡只看得到數量，看不到店家的好友名單和訊息內容。"
            width="wide"
        >
            <Tabs
                items={[
                    { key: 'overview', label: '總覽', children: <OverviewTab /> },
                    { key: 'invites', label: '開店邀請', children: <InvitationsTab /> },
                    { key: 'workspaces', label: '店家', children: <WorkspacesTab /> },
                    { key: 'users', label: '使用者', children: <UsersTab /> },
                ]}
            />
        </Page>
    );
}

function OverviewTab() {
    const { data, isLoading } = useAdminOverview();
    const stats: { title: string; value?: number; suffix?: string }[] = [
        { title: '店家', value: data?.workspaces, suffix: data ? `家（使用中 ${data.activeWorkspaces}）` : undefined },
        { title: '使用者', value: data?.users, suffix: '人' },
        { title: '綁定的官方帳號', value: data?.accounts, suffix: '個' },
        { title: '好友總數', value: data?.friends, suffix: '人' },
        { title: '這個月送出的訊息', value: data?.messagesSentThisMonth, suffix: '則' },
        { title: '這個月 AI 回覆', value: data?.aiRepliesThisMonth, suffix: '次' },
        { title: '還沒註冊的邀請', value: data?.pendingInvitations, suffix: '封' },
    ];
    return (
        <div className="space-y-4">
            {data && (
                <Alert
                    type={data.inviteOnly ? 'info' : 'warning'}
                    showIcon
                    title={data.inviteOnly ? '目前只開放受邀的人註冊：要讓新店家進來，到「開店邀請」寄邀請信。' : '目前任何人都能註冊。'}
                />
            )}
            <Row gutter={[12, 12]}>
                {stats.map((s) => (
                    <Col key={s.title} xs={12} md={8} xl={6}>
                        <Card size="small" loading={isLoading}>
                            <Statistic title={s.title} value={s.value ?? 0} suffix={<span className="text-sm">{s.suffix}</span>} />
                        </Card>
                    </Col>
                ))}
            </Row>
            <Typography.Paragraph type="secondary" className="text-xs">
                「這個月」以台灣時間每月 1 號開始算。訊息只算推播（會用到店家 LINE 方案的額度），回覆訊息免費不算在內。
            </Typography.Paragraph>
        </div>
    );
}

function InvitationsTab() {
    const { data = [], isLoading } = usePlatformInvitations();
    const invite = useInvitePlatform();
    const revoke = useRevokePlatformInvitation();
    const [email, setEmail] = useState('');
    const [note, setNote] = useState('');
    const [created, setCreated] = useState<PlatformInvitation | null>(null);

    const send = () => {
        const e = email.trim();
        if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(e)) {
            toast.error('Email 格式不正確');
            return;
        }
        invite.mutate(
            { email: e, note: note.trim() || undefined },
            {
                onSuccess: (res) => {
                    setCreated(res.data ?? null);
                    setEmail('');
                    setNote('');
                },
            },
        );
    };

    const statusCell = (i: PlatformInvitation) => (
        <div>
            <Tag color={statusTag[i.status].color}>{statusTag[i.status].label}</Tag>
            <Typography.Text type="secondary" className="text-xs">
                {i.status === 'accepted' ? `${fmtDate(i.acceptedAt)} 註冊` : i.status === 'pending' ? `${fmtDate(i.expiresAt)} 前有效` : ''}
            </Typography.Text>
        </div>
    );
    const revokeButton = (i: PlatformInvitation) =>
        i.status === 'pending' && (
            <Button
                size="small"
                icon={<Trash2 size={14} />}
                loading={revoke.isPending && revoke.variables === i.id}
                onClick={() => revoke.mutate(i.id, { onSuccess: () => toast.success('已取消邀請') })}
            >
                取消
            </Button>
        );

    const columns: ColumnsType<PlatformInvitation> = [
        { title: 'Email', key: 'email', render: (_, i) => <span className="break-all">{i.email}</span> },
        { title: '備註', dataIndex: 'note', render: (n: string | null) => n ?? <Typography.Text type="secondary">—</Typography.Text> },
        { title: '狀態', key: 'status', render: (_, i) => statusCell(i) },
        { title: '寄出', key: 'createdAt', render: (_, i) => fmtDate(i.createdAt) },
        { key: 'actions', align: 'right', width: 96, render: (_, i) => revokeButton(i) },
    ];

    return (
        <div className="space-y-4">
            <Card title="寄開店邀請">
                <Typography.Paragraph type="secondary">
                    按「寄出邀請」後會寄信給對方，畫面也會給你一條連結，可以直接用 LINE 傳給對方。對方點連結就能註冊、建立自己的店家（不用再驗證 Email）。連結 14 天內有效、只能用一次。
                </Typography.Paragraph>
                <Form layout="vertical" component="form" onFinish={send} requiredMark={false}>
                    <Row gutter={12}>
                        <Col xs={24} md={10}>
                            <Form.Item label="對方的 Email" htmlFor="invite-email">
                                <Input id="invite-email" type="email" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="off" />
                            </Form.Item>
                        </Col>
                        <Col xs={24} md={10}>
                            <Form.Item label="備註（只有你看得到，選填）" htmlFor="invite-note">
                                <Input
                                    id="invite-note"
                                    value={note}
                                    onChange={(e) => setNote(e.target.value)}
                                    maxLength={100}
                                    placeholder="例如：姊姊的網拍店"
                                />
                            </Form.Item>
                        </Col>
                        <Col xs={24} md={4} className="md:pt-[30px]">
                            <Button type="primary" htmlType="submit" icon={<Send size={16} />} loading={invite.isPending} block>
                                寄出邀請
                            </Button>
                        </Col>
                    </Row>
                </Form>
                {created?.link && (
                    <div className="mt-2">
                        <InviteLinkResult email={created.email} link={created.link} emailSent={created.emailSent} />
                    </div>
                )}
            </Card>

            <Card title="寄過的邀請" styles={{ body: { padding: 0 } }}>
                <div className="p-3 md:p-0">
                    <ResponsiveTable<PlatformInvitation>
                        rowKey="id"
                        columns={columns}
                        dataSource={data}
                        loading={isLoading}
                        pagination={false}
                        locale={{ emptyText: '還沒寄過邀請' }}
                        mobileCard={(i) => (
                            <Card size="small">
                                <Flex justify="space-between" align="start" gap={8}>
                                    <div className="min-w-0">
                                        <div className="font-medium break-all">{i.email}</div>
                                        {i.note && (
                                            <Typography.Text type="secondary" className="text-xs">
                                                {i.note}
                                            </Typography.Text>
                                        )}
                                    </div>
                                    {revokeButton(i)}
                                </Flex>
                                <div className="mt-2">{statusCell(i)}</div>
                            </Card>
                        )}
                    />
                </div>
            </Card>
        </div>
    );
}

function WorkspacesTab() {
    const { data = [], isLoading } = useAdminWorkspaces();
    const disable = useDisableWorkspace();
    const enable = useEnableWorkspace();
    const [disabling, setDisabling] = useState<AdminWorkspace | null>(null);
    const [reason, setReason] = useState('');

    const nameCell = (w: AdminWorkspace) => (
        <div className="min-w-0">
            <div className="font-medium break-words">
                {w.name}
                {w.disabledAt && (
                    <Tag color="red" className="ml-2">
                        已暫停
                    </Tag>
                )}
            </div>
            <Typography.Text type="secondary" className="text-xs break-all">
                {w.ownerEmail ?? '沒有擁有者'}・{fmtDate(w.createdAt)} 建立
            </Typography.Text>
            {w.disabledAt && (
                <div>
                    <Typography.Text type="danger" className="text-xs">
                        {fmtDate(w.disabledAt)} 暫停{w.disabledReason ? `：${w.disabledReason}` : ''}
                    </Typography.Text>
                </div>
            )}
        </div>
    );

    const actionButton = (w: AdminWorkspace) =>
        w.disabledAt ? (
            <Button
                size="small"
                icon={<RotateCcw size={14} />}
                loading={enable.isPending && enable.variables === w.id}
                onClick={() => enable.mutate(w.id, { onSuccess: () => toast.success(`已恢復「${w.name}」`) })}
            >
                恢復
            </Button>
        ) : (
            <Button
                size="small"
                danger
                icon={<Ban size={14} />}
                onClick={() => {
                    setReason('');
                    setDisabling(w);
                }}
            >
                暫停
            </Button>
        );

    const usage = (w: AdminWorkspace) => [
        { label: '官方帳號', value: w.accounts },
        { label: '成員', value: w.members },
        { label: '好友', value: w.friends },
        { label: '本月推播', value: w.broadcastsThisMonth },
        { label: '本月訊息', value: w.messagesSentThisMonth },
        { label: '本月自動回覆', value: w.autoRepliesThisMonth },
        { label: '本月 AI', value: w.aiRepliesThisMonth },
    ];

    const num = (key: keyof AdminWorkspace, title: string) => ({
        title,
        key,
        align: 'right' as const,
        render: (_: unknown, w: AdminWorkspace) => (w[key] as number).toLocaleString('zh-TW'),
    });

    const columns: ColumnsType<AdminWorkspace> = [
        { title: '店家', key: 'name', render: (_, w) => nameCell(w) },
        num('accounts', '官方帳號'),
        num('members', '成員'),
        num('friends', '好友'),
        num('broadcastsThisMonth', '本月推播'),
        num('messagesSentThisMonth', '本月訊息'),
        num('autoRepliesThisMonth', '本月自動回覆'),
        num('aiRepliesThisMonth', '本月 AI'),
        { title: '最近活動', key: 'last', render: (_, w) => <Typography.Text type="secondary">{fmtTime(w.lastActivityAt)}</Typography.Text> },
        { key: 'actions', align: 'right', render: (_, w) => actionButton(w) },
    ];

    return (
        <div className="space-y-3">
            <Typography.Paragraph type="secondary" className="text-sm">
                暫停店家：店家的人登入後只會看到「已暫停」的說明，自動回覆和預約的推播也會停止；資料都保留，按「恢復」就回到原樣。
            </Typography.Paragraph>
            <Card styles={{ body: { padding: 0 } }}>
                <div className="p-3 md:p-0">
                    <ResponsiveTable<AdminWorkspace>
                        rowKey="id"
                        columns={columns}
                        dataSource={data}
                        loading={isLoading}
                        pagination={false}
                        locale={{ emptyText: '還沒有店家' }}
                        mobileCard={(w) => (
                            <Card size="small">
                                <Flex justify="space-between" align="start" gap={8}>
                                    {nameCell(w)}
                                    {actionButton(w)}
                                </Flex>
                                <div className="mt-3 grid grid-cols-3 gap-2 text-center">
                                    {usage(w).map((u) => (
                                        <div key={u.label}>
                                            <div className="font-medium">{u.value.toLocaleString('zh-TW')}</div>
                                            <Typography.Text type="secondary" className="text-xs">
                                                {u.label}
                                            </Typography.Text>
                                        </div>
                                    ))}
                                </div>
                                <Typography.Text type="secondary" className="mt-2 block text-xs">
                                    最近活動：{fmtTime(w.lastActivityAt)}
                                </Typography.Text>
                            </Card>
                        )}
                    />
                </div>
            </Card>

            <Modal
                open={!!disabling}
                title={`暫停「${disabling?.name ?? ''}」？`}
                onCancel={() => setDisabling(null)}
                footer={
                    <Flex justify="end" gap={8} wrap>
                        <Button onClick={() => setDisabling(null)} autoInsertSpace={false}>
                            取消
                        </Button>
                        <Button
                            type="primary"
                            danger
                            autoInsertSpace={false}
                            loading={disable.isPending}
                            onClick={() =>
                                disabling &&
                                disable.mutate(
                                    { id: disabling.id, reason: reason.trim() || undefined },
                                    {
                                        onSuccess: () => {
                                            toast.success(`已暫停「${disabling.name}」`);
                                            setDisabling(null);
                                        },
                                    },
                                )
                            }
                        >
                            暫停
                        </Button>
                    </Flex>
                }
            >
                <Typography.Paragraph type="secondary">
                    暫停後這個店家的人不能使用 LineConsole，自動回覆和預約的推播也會停止。資料不會刪掉，之後可以恢復。
                </Typography.Paragraph>
                <Form layout="vertical">
                    <Form.Item label="原因（店家的人會看到，選填）" htmlFor="disable-reason">
                        <Input id="disable-reason" value={reason} onChange={(e) => setReason(e.target.value)} maxLength={200} placeholder="例如：違反使用條款" />
                    </Form.Item>
                </Form>
            </Modal>
        </div>
    );
}

function UsersTab() {
    const { data = [], isLoading } = useAdminUsers();

    const nameCell = (u: AdminUser) => (
        <div className="min-w-0">
            <div className="font-medium break-words">
                {u.displayName}
                {u.isPlatformAdmin && (
                    <Tag color="purple" className="ml-2">
                        平台管理員
                    </Tag>
                )}
            </div>
            <Typography.Text type="secondary" className="text-xs break-all">
                {u.email}
                <Button
                    type="text"
                    size="small"
                    aria-label={`複製 ${u.email}`}
                    icon={<Copy size={12} />}
                    onClick={async () => {
                        await navigator.clipboard?.writeText(u.email);
                        toast.success('已複製 Email');
                    }}
                />
            </Typography.Text>
        </div>
    );
    const confirmed = (u: AdminUser) => (u.emailConfirmed ? <Tag color="green">已驗證</Tag> : <Tag>還沒驗證</Tag>);
    const workspaces = (u: AdminUser) =>
        u.workspaces.length ? u.workspaces.join('、') : <Typography.Text type="secondary">沒有店家</Typography.Text>;

    const columns: ColumnsType<AdminUser> = [
        { title: '使用者', key: 'name', render: (_, u) => nameCell(u) },
        { title: 'Email', key: 'confirmed', render: (_, u) => confirmed(u) },
        { title: '店家', key: 'workspaces', render: (_, u) => workspaces(u) },
        { title: '註冊', key: 'createdAt', render: (_, u) => fmtDate(u.createdAt) },
    ];

    return (
        <Card styles={{ body: { padding: 0 } }}>
            <div className="p-3 md:p-0">
                <ResponsiveTable<AdminUser>
                    rowKey="id"
                    columns={columns}
                    dataSource={data}
                    loading={isLoading}
                    pagination={false}
                    mobileCard={(u) => (
                        <Card size="small">
                            {nameCell(u)}
                            <Flex align="center" gap={8} wrap className="mt-2 text-sm">
                                {confirmed(u)}
                                <span>{workspaces(u)}</span>
                            </Flex>
                            <Typography.Text type="secondary" className="mt-1 block text-xs">
                                {fmtDate(u.createdAt)} 註冊
                            </Typography.Text>
                        </Card>
                    )}
                />
            </div>
        </Card>
    );
}
