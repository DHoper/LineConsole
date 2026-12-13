import { Button, Card, Flex, Input, Modal, Select, Tag, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { Check, LogOut, Pencil, Trash2, X } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';

import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { useAuth } from '@/features/auth/stores/useAuth';
import { roleNames, type WorkspaceRole } from '@/features/auth/types';
import { toast } from '@/libs/ui/toast';

import {
    type Member,
    useChangeRole,
    useRemoveMember,
    useRenameWorkspace,
    useRevokeInvitation,
    useTeam,
    useWorkspaceDetail,
    workspaceAPI,
} from '../api/workspaceAPI';
import InviteDialog from '../components/InviteDialog';

const dateFormat = new Intl.DateTimeFormat('zh-TW', { year: 'numeric', month: '2-digit', day: '2-digit' });

const roleColor: Record<WorkspaceRole, string> = { Owner: 'green', Admin: 'blue', Member: 'default' };

/** 團隊：店家名稱、成員、待接受的邀請。擁有者可以改角色；管理員以上可以邀請、移除成員 */
export default function TeamPage() {
    const navigate = useNavigate();
    const { can, role: myRole, refresh, workspaces, switchWorkspace } = useAuth();
    const { data: ws } = useWorkspaceDetail();
    const { data: team, isLoading } = useTeam();
    const rename = useRenameWorkspace();
    const changeRole = useChangeRole();
    const removeMember = useRemoveMember();
    const revoke = useRevokeInvitation();
    const [editingName, setEditingName] = useState<string | null>(null);
    const [removing, setRemoving] = useState<Member | null>(null);
    const [leaving, setLeaving] = useState(false);

    const isAdmin = can('Admin');
    const isOwner = myRole === 'Owner';

    const saveName = () => {
        if (!editingName?.trim()) return;
        rename.mutate(editingName.trim(), {
            onSuccess: () => {
                toast.success('已更新店家名稱');
                setEditingName(null);
            },
        });
    };

    const leave = async () => {
        await workspaceAPI.leave();
        toast.success('已離開這個店家');
        const other = workspaces.find((w) => w.id !== ws?.id);
        if (other) switchWorkspace(other.id);
        await refresh();
        setLeaving(false);
        navigate('/dashboard');
    };

    const canRemove = (m: Member) => isAdmin && !m.isMe && m.role !== 'Owner' && (isOwner || m.role === 'Member');

    const memberName = (m: Member) => (
        <div className="min-w-0">
            <div className="font-medium break-words">
                {m.displayName}
                {m.isMe && (
                    <Typography.Text type="secondary" className="ml-2 text-xs">
                        （你）
                    </Typography.Text>
                )}
            </div>
            <Typography.Text type="secondary" className="text-xs break-all">
                {m.email}
            </Typography.Text>
        </div>
    );

    const roleCell = (m: Member) =>
        isOwner && m.role !== 'Owner' ? (
            <Select
                value={m.role}
                aria-label={`${m.displayName} 的角色`}
                style={{ width: 112 }}
                onChange={(v: WorkspaceRole) =>
                    changeRole.mutate(
                        { userProfileId: m.userProfileId, role: v },
                        { onSuccess: () => toast.success(`已把 ${m.displayName} 設為${roleNames[v]}`) },
                    )
                }
                options={[
                    { value: 'Admin', label: '管理員' },
                    { value: 'Member', label: '成員' },
                ]}
            />
        ) : (
            <Tag color={roleColor[m.role]}>{roleNames[m.role]}</Tag>
        );

    const removeButton = (m: Member) =>
        canRemove(m) && (
            <Button type="text" danger size="small" onClick={() => setRemoving(m)} autoInsertSpace={false}>
                移除
            </Button>
        );

    const columns: ColumnsType<Member> = [
        { title: '成員', key: 'name', render: (_, m) => memberName(m) },
        { title: '角色', key: 'role', render: (_, m) => roleCell(m) },
        {
            title: '加入日期',
            key: 'joinedAt',
            render: (_, m) => <Typography.Text type="secondary">{dateFormat.format(new Date(m.joinedAt))}</Typography.Text>,
        },
        { key: 'actions', align: 'right', width: 96, render: (_, m) => removeButton(m) },
    ];

    const title =
        editingName !== null ? (
            <Flex align="center" gap={4} wrap>
                <Input
                    value={editingName}
                    onChange={(e) => setEditingName(e.target.value)}
                    maxLength={100}
                    autoFocus
                    style={{ width: 'min(16rem, 60vw)' }}
                    aria-label="店家名稱"
                />
                <Button type="text" icon={<Check size={16} />} onClick={saveName} loading={rename.isPending} aria-label="儲存" />
                <Button type="text" icon={<X size={16} />} onClick={() => setEditingName(null)} aria-label="取消" />
            </Flex>
        ) : (
            <span className="inline-flex items-center gap-1 break-words">
                {ws?.name ?? '團隊'}
                {isAdmin && ws && <Button type="text" icon={<Pencil size={16} />} onClick={() => setEditingName(ws.name)} aria-label="修改店家名稱" />}
            </span>
        );

    return (
        <Page
            title={title}
            description={ws ? `${ws.memberCount} 位成員・${ws.accountCount} 個官方帳號・你的角色：${roleNames[ws.myRole]}` : ' '}
            extra={isAdmin && <InviteDialog />}
        >
            <Card title="團隊成員" styles={{ body: { padding: 0 } }}>
                <div className="p-3 md:p-0">
                    <ResponsiveTable<Member>
                        rowKey="userProfileId"
                        columns={columns}
                        dataSource={team?.members ?? []}
                        loading={isLoading}
                        pagination={false}
                        mobileCard={(m) => (
                            <Card size="small">
                                <Flex justify="space-between" align="start" gap={8}>
                                    {memberName(m)}
                                    {removeButton(m)}
                                </Flex>
                                <Flex justify="space-between" align="center" gap={8} wrap className="mt-3">
                                    {roleCell(m)}
                                    <Typography.Text type="secondary" className="text-xs">
                                        {dateFormat.format(new Date(m.joinedAt))} 加入
                                    </Typography.Text>
                                </Flex>
                            </Card>
                        )}
                    />
                </div>
            </Card>

            {isAdmin && (team?.invitations.length ?? 0) > 0 && (
                <Card title="等待接受的邀請">
                    <div className="divide-y divide-gray-100">
                        {team!.invitations.map((i) => (
                            <div key={i.id} className="py-3 first:!pt-0 last:!pb-0">
                                <Flex justify="space-between" align="center" gap={8} wrap className="w-full">
                                    <div className="min-w-0">
                                        <div className="font-medium break-all">{i.email}</div>
                                        <Typography.Text type="secondary" className="text-xs">
                                            {roleNames[i.role]}・{dateFormat.format(new Date(i.expiresAt))} 前有效{i.invitedBy ? `・${i.invitedBy} 邀請` : ''}
                                        </Typography.Text>
                                    </div>
                                    <Button
                                        size="small"
                                        icon={<Trash2 size={14} />}
                                        loading={revoke.isPending && revoke.variables === i.id}
                                        onClick={() => revoke.mutate(i.id, { onSuccess: () => toast.success('已取消邀請') })}
                                    >
                                        取消邀請
                                    </Button>
                                </Flex>
                            </div>
                        ))}
                    </div>
                </Card>
            )}

            <Card title="角色說明">
                <ul className="space-y-2 text-sm">
                    <li className="flex items-start gap-2">
                        <Tag color={roleColor.Owner} className="shrink-0">擁有者</Tag>
                        <span>全部權限，包含改成員角色、之後的方案與付款。每個店家一位。</span>
                    </li>
                    <li className="flex items-start gap-2">
                        <Tag color={roleColor.Admin} className="shrink-0">管理員</Tag>
                        <span>綁定／解除官方帳號、邀請和移除成員、看操作紀錄。</span>
                    </li>
                    <li className="flex items-start gap-2">
                        <Tag color={roleColor.Member} className="shrink-0">成員</Tag>
                        <span>日常操作（圖文選單、好友等）。</span>
                    </li>
                </ul>
            </Card>

            {!isOwner && myRole && (
                <div>
                    <Button danger icon={<LogOut size={16} />} onClick={() => setLeaving(true)}>
                        離開這個店家
                    </Button>
                </div>
            )}

            <Modal
                open={!!removing}
                title={`移除 ${removing?.displayName ?? ''}？`}
                onCancel={() => setRemoving(null)}
                footer={
                    <Flex justify="end" gap={8} wrap>
                        <Button onClick={() => setRemoving(null)} autoInsertSpace={false}>
                            取消
                        </Button>
                        <Button
                            type="primary"
                            danger
                            autoInsertSpace={false}
                            loading={removeMember.isPending}
                            onClick={() =>
                                removing &&
                                removeMember.mutate(removing.userProfileId, {
                                    onSuccess: () => {
                                        toast.success('已移除');
                                        setRemoving(null);
                                    },
                                })
                            }
                        >
                            移除
                        </Button>
                    </Flex>
                }
            >
                <Typography.Paragraph type="secondary">移除後他就看不到這個店家的任何資料。之後可以再邀請回來。</Typography.Paragraph>
            </Modal>

            <Modal
                open={leaving}
                title={`離開「${ws?.name ?? ''}」？`}
                onCancel={() => setLeaving(false)}
                footer={
                    <Flex justify="end" gap={8} wrap>
                        <Button onClick={() => setLeaving(false)} autoInsertSpace={false}>
                            取消
                        </Button>
                        <Button type="primary" danger onClick={leave} autoInsertSpace={false}>
                            離開
                        </Button>
                    </Flex>
                }
            >
                <Typography.Paragraph type="secondary">離開後就看不到這個店家的資料，要回來需要請管理員重新邀請。</Typography.Paragraph>
            </Modal>
        </Page>
    );
}
