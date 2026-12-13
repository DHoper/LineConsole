import { UserPlus } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { useAuth } from '@/features/auth/stores/useAuth';
import type { WorkspaceRole } from '@/features/auth/types';

import { useInvite } from '../api/workspaceAPI';

/** 邀請成員：寄一封邀請信，對方 7 天內點連結加入（沒帳號的直接註冊） */
export default function InviteDialog() {
    const [open, setOpen] = useState(false);
    const [email, setEmail] = useState('');
    const [role, setRole] = useState<WorkspaceRole>('Member');
    const invite = useInvite();
    const { role: myRole } = useAuth();

    const submit = (e: React.FormEvent) => {
        e.preventDefault();
        if (!email.trim()) {
            toast.warning('請輸入 Email');
            return;
        }
        invite.mutate(
            { email: email.trim(), role },
            {
                onSuccess: () => {
                    toast.success(`邀請信已寄給 ${email.trim()}`);
                    setEmail('');
                    setRole('Member');
                    setOpen(false);
                },
            },
        );
    };

    return (
        <Dialog open={open} onOpenChange={setOpen}>
            <DialogTrigger asChild>
                <Button>
                    <UserPlus className="w-4 h-4 mr-2" />
                    邀請成員
                </Button>
            </DialogTrigger>
            <DialogContent className="max-w-md">
                <DialogHeader>
                    <DialogTitle>邀請成員</DialogTitle>
                </DialogHeader>
                <form onSubmit={submit} className="space-y-4">
                    <div className="space-y-1.5">
                        <Label htmlFor="invite-email">Email</Label>
                        <Input id="invite-email" type="email" value={email} onChange={(e) => setEmail(e.target.value)} placeholder="staff@example.com" />
                    </div>
                    <div className="space-y-1.5">
                        <Label>角色</Label>
                        <Select value={role} onValueChange={(v) => setRole(v as WorkspaceRole)}>
                            <SelectTrigger className="w-full">
                                <SelectValue />
                            </SelectTrigger>
                            <SelectContent>
                                <SelectItem value="Member">成員：日常操作（圖文選單、好友等）</SelectItem>
                                {myRole === 'Owner' && <SelectItem value="Admin">管理員：再加上綁定帳號、管理團隊</SelectItem>}
                            </SelectContent>
                        </Select>
                    </div>
                    <p className="text-xs text-muted-foreground">對方會收到邀請信，7 天內點連結加入；還沒有帳號的人可以直接註冊。</p>
                    <div className="flex justify-end gap-2">
                        <Button type="button" variant="outline" onClick={() => setOpen(false)}>
                            取消
                        </Button>
                        <Button type="submit" disabled={invite.isPending}>
                            {invite.isPending ? '寄送中...' : '寄出邀請'}
                        </Button>
                    </div>
                </form>
            </DialogContent>
        </Dialog>
    );
}
