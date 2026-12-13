import { Check, LogOut, Pencil, Trash2, X } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { toast } from 'sonner';

import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { useAuth } from '@/features/auth/stores/useAuth';
import { roleNames, type WorkspaceRole } from '@/features/auth/types';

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

const roleBadge: Record<WorkspaceRole, 'default' | 'secondary' | 'outline'> = { Owner: 'default', Admin: 'secondary', Member: 'outline' };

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

    return (
        <div className="p-6 space-y-6 max-w-5xl mx-auto">
            <div className="flex items-start justify-between gap-4">
                <div className="space-y-1">
                    {editingName !== null ? (
                        <div className="flex items-center gap-2">
                            <Input value={editingName} onChange={(e) => setEditingName(e.target.value)} className="h-9 w-64" maxLength={100} autoFocus />
                            <Button size="icon" variant="ghost" onClick={saveName} disabled={rename.isPending} aria-label="儲存">
                                <Check className="w-4 h-4" />
                            </Button>
                            <Button size="icon" variant="ghost" onClick={() => setEditingName(null)} aria-label="取消">
                                <X className="w-4 h-4" />
                            </Button>
                        </div>
                    ) : (
                        <h1 className="text-2xl font-bold flex items-center gap-2">
                            {ws?.name ?? '團隊'}
                            {isAdmin && ws && (
                                <Button size="icon" variant="ghost" onClick={() => setEditingName(ws.name)} aria-label="修改店家名稱">
                                    <Pencil className="w-4 h-4" />
                                </Button>
                            )}
                        </h1>
                    )}
                    <p className="text-sm text-muted-foreground">
                        {ws ? `${ws.memberCount} 位成員・${ws.accountCount} 個官方帳號・你的角色：${roleNames[ws.myRole]}` : ' '}
                    </p>
                </div>
                {isAdmin && <InviteDialog />}
            </div>

            <div className="rounded-lg border bg-white">
                <Table>
                    <TableHeader>
                        <TableRow>
                            <TableHead>成員</TableHead>
                            <TableHead>角色</TableHead>
                            <TableHead>加入日期</TableHead>
                            <TableHead className="w-24" />
                        </TableRow>
                    </TableHeader>
                    <TableBody>
                        {isLoading && (
                            <TableRow>
                                <TableCell colSpan={4} className="text-muted-foreground">載入中...</TableCell>
                            </TableRow>
                        )}
                        {team?.members.map((m) => (
                            <TableRow key={m.userProfileId}>
                                <TableCell>
                                    <div className="font-medium">
                                        {m.displayName}
                                        {m.isMe && <span className="ml-2 text-xs text-muted-foreground">（你）</span>}
                                    </div>
                                    <div className="text-xs text-muted-foreground">{m.email}</div>
                                </TableCell>
                                <TableCell>
                                    {isOwner && m.role !== 'Owner' ? (
                                        <Select
                                            value={m.role}
                                            onValueChange={(v) =>
                                                changeRole.mutate(
                                                    { userProfileId: m.userProfileId, role: v as WorkspaceRole },
                                                    { onSuccess: () => toast.success(`已把 ${m.displayName} 設為${roleNames[v as WorkspaceRole]}`) },
                                                )
                                            }
                                        >
                                            <SelectTrigger className="w-28 h-8" aria-label={`${m.displayName} 的角色`}>
                                                <SelectValue />
                                            </SelectTrigger>
                                            <SelectContent>
                                                <SelectItem value="Admin">管理員</SelectItem>
                                                <SelectItem value="Member">成員</SelectItem>
                                            </SelectContent>
                                        </Select>
                                    ) : (
                                        <Badge variant={roleBadge[m.role]}>{roleNames[m.role]}</Badge>
                                    )}
                                </TableCell>
                                <TableCell className="text-sm text-muted-foreground">{dateFormat.format(new Date(m.joinedAt))}</TableCell>
                                <TableCell className="text-right">
                                    {isAdmin && !m.isMe && m.role !== 'Owner' && (isOwner || m.role === 'Member') && (
                                        <Button size="sm" variant="ghost" className="text-destructive" onClick={() => setRemoving(m)}>
                                            移除
                                        </Button>
                                    )}
                                </TableCell>
                            </TableRow>
                        ))}
                    </TableBody>
                </Table>
            </div>

            {isAdmin && (team?.invitations.length ?? 0) > 0 && (
                <div className="space-y-2">
                    <h2 className="font-semibold">等待接受的邀請</h2>
                    <div className="rounded-lg border bg-white divide-y">
                        {team!.invitations.map((i) => (
                            <div key={i.id} className="flex items-center justify-between px-4 py-3 text-sm">
                                <div>
                                    <span className="font-medium">{i.email}</span>
                                    <span className="ml-2 text-muted-foreground">
                                        {roleNames[i.role]}・{dateFormat.format(new Date(i.expiresAt))} 前有效{i.invitedBy ? `・${i.invitedBy} 邀請` : ''}
                                    </span>
                                </div>
                                <Button size="sm" variant="ghost" onClick={() => revoke.mutate(i.id, { onSuccess: () => toast.success('已取消邀請') })}>
                                    <Trash2 className="w-4 h-4 mr-1" />
                                    取消邀請
                                </Button>
                            </div>
                        ))}
                    </div>
                </div>
            )}

            <div className="rounded-lg border bg-white p-4 text-sm text-muted-foreground space-y-1">
                <p className="font-medium text-foreground">角色說明</p>
                <p>・擁有者：全部權限，包含改成員角色、之後的方案與付款。每個店家一位。</p>
                <p>・管理員：綁定／解除官方帳號、邀請和移除成員、看操作紀錄。</p>
                <p>・成員：日常操作（圖文選單、好友等）。</p>
            </div>

            {!isOwner && myRole && (
                <Button variant="outline" className="text-destructive" onClick={() => setLeaving(true)}>
                    <LogOut className="w-4 h-4 mr-2" />
                    離開這個店家
                </Button>
            )}

            <Dialog open={!!removing} onOpenChange={(o) => !o && setRemoving(null)}>
                <DialogContent className="max-w-md">
                    <DialogHeader>
                        <DialogTitle>移除 {removing?.displayName}？</DialogTitle>
                    </DialogHeader>
                    <p className="text-sm text-muted-foreground">移除後他就看不到這個店家的任何資料。之後可以再邀請回來。</p>
                    <div className="flex justify-end gap-2">
                        <Button variant="outline" onClick={() => setRemoving(null)}>取消</Button>
                        <Button variant="destructive" disabled={removeMember.isPending} onClick={() =>
                            removing && removeMember.mutate(removing.userProfileId, {
                                onSuccess: () => {
                                    toast.success('已移除');
                                    setRemoving(null);
                                },
                            })
                        }>
                            移除
                        </Button>
                    </div>
                </DialogContent>
            </Dialog>

            <Dialog open={leaving} onOpenChange={setLeaving}>
                <DialogContent className="max-w-md">
                    <DialogHeader>
                        <DialogTitle>離開「{ws?.name}」？</DialogTitle>
                    </DialogHeader>
                    <p className="text-sm text-muted-foreground">離開後就看不到這個店家的資料，要回來需要請管理員重新邀請。</p>
                    <div className="flex justify-end gap-2">
                        <Button variant="outline" onClick={() => setLeaving(false)}>取消</Button>
                        <Button variant="destructive" onClick={leave}>離開</Button>
                    </div>
                </DialogContent>
            </Dialog>
        </div>
    );
}
