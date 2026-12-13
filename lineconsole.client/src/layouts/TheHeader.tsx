import { Building2, Check, ChevronDown, LogOut, Plus, Settings, Store } from "lucide-react";
import { useNavigate } from "react-router-dom";

import { Button } from "@/components/ui/button";
import {
    DropdownMenu,
    DropdownMenuContent,
    DropdownMenuItem,
    DropdownMenuLabel,
    DropdownMenuSeparator,
    DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { useAccounts } from "@/features/accounts/api/accountsAPI";
import { useCurrentAccount, useCurrentAccountStore } from "@/features/accounts/stores/currentAccount";
import { useAuth } from "@/features/auth/stores/useAuth";
import { roleNames } from "@/features/auth/types";
import { cn } from "@/libs/ui/utils";

// 名字的第一個字（大頭貼用）
const getInitial = (name?: string) => {
    if (!name) return "U";
    const char = name.trim().charAt(0);
    return /^[A-Za-z0-9一-龥]$/.test(char) ? char.toUpperCase() : "U";
};

/** 上方列：左邊切換店家、官方帳號；右邊個人選單 */
export default function TheHeader() {
    const navigate = useNavigate();
    const { user, logout, workspace, workspaces, switchWorkspace, can } = useAuth();

    const currentChannel = useCurrentAccount();
    const setAccountId = useCurrentAccountStore((s) => s.setAccountId);
    const { data: accounts = [] } = useAccounts(!!user);

    const handleLogout = async () => {
        await logout();
        navigate("/auth/login");
    };

    if (!user) return null;

    return (
        <header className="flex items-center justify-between h-16 px-6 bg-background border-b border-border">
            <div className="flex items-center gap-2 min-w-0">
                {/* 店家（工作區）：加入多個店家的人才需要切換 */}
                {workspace && (
                    <DropdownMenu>
                        <DropdownMenuTrigger asChild>
                            <Button variant="ghost" className="h-10 px-3 flex items-center gap-2" aria-label="切換店家">
                                <Store className="w-4 h-4 opacity-70" />
                                <span className="truncate max-w-[10rem] text-sm font-medium" title={workspace.name}>{workspace.name}</span>
                                <ChevronDown className="w-4 h-4 opacity-70" />
                            </Button>
                        </DropdownMenuTrigger>
                        <DropdownMenuContent align="start" className="min-w-56">
                            <DropdownMenuLabel className="text-xs text-muted-foreground">店家</DropdownMenuLabel>
                            {workspaces.map((w) => (
                                <DropdownMenuItem key={w.id} onClick={() => w.id !== workspace.id && switchWorkspace(w.id)}
                                    className={cn("flex items-center justify-between gap-3 cursor-pointer", w.id === workspace.id && "bg-muted")}>
                                    <span className="truncate">{w.name}</span>
                                    <span className="flex items-center gap-1 text-xs text-muted-foreground">
                                        {roleNames[w.role]}
                                        {w.id === workspace.id && <Check className="w-4 h-4 text-primary" />}
                                    </span>
                                </DropdownMenuItem>
                            ))}
                            <DropdownMenuSeparator />
                            <DropdownMenuItem onClick={() => navigate("/team")} className="cursor-pointer">
                                <Settings className="w-4 h-4 mr-2" />
                                團隊與店家設定
                            </DropdownMenuItem>
                        </DropdownMenuContent>
                    </DropdownMenu>
                )}

                <span className="text-muted-foreground/50">/</span>

                {/* 官方帳號 */}
                {currentChannel ? (
                    <DropdownMenu>
                        <DropdownMenuTrigger asChild>
                            <Button variant="ghost" className="h-10 px-3 flex items-center gap-2 rounded-md transition-colors hover:bg-accent">
                                <div className="w-2.5 h-2.5 rounded-full bg-green-500" />
                                <span className="truncate max-w-[10rem] text-sm font-medium" title={currentChannel.channelName}>
                                    {currentChannel.channelName}
                                </span>
                                <ChevronDown className="w-4 h-4 opacity-70" />
                            </Button>
                        </DropdownMenuTrigger>
                        <DropdownMenuContent align="start" sideOffset={4} className="min-w-[var(--radix-dropdown-menu-trigger-width)] w-auto">
                            {accounts.map((account) => {
                                const isActive = account.id === currentChannel.id;
                                return (
                                    <DropdownMenuItem key={account.id} onClick={() => setAccountId(account.id)}
                                        className={cn("flex items-center justify-between px-3 py-2 rounded-md cursor-pointer", isActive && "bg-muted")}>
                                        <span className="truncate">{account.channelName}</span>
                                        {isActive && <Check className="w-4 h-4 text-primary" />}
                                    </DropdownMenuItem>
                                );
                            })}
                            <DropdownMenuSeparator />
                            <DropdownMenuItem onClick={() => navigate("/accounts")} className="px-3 py-2 cursor-pointer">
                                <Building2 className="w-4 h-4 mr-2" />
                                管理官方帳號
                            </DropdownMenuItem>
                        </DropdownMenuContent>
                    </DropdownMenu>
                ) : can("Admin") ? (
                    <Button variant="outline" size="sm" onClick={() => navigate("/accounts")}>
                        <Plus className="w-4 h-4 mr-1" />
                        綁定 LINE 官方帳號
                    </Button>
                ) : (
                    <span className="text-sm text-muted-foreground">這個店家還沒有官方帳號</span>
                )}
            </div>

            <DropdownMenu>
                <DropdownMenuTrigger asChild>
                    <Button variant="ghost" size="icon" aria-label="個人選單"
                        className="rounded-full h-10 w-10 transition-colors hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none">
                        <div className="w-8 h-8 rounded-full bg-muted flex items-center justify-center text-sm font-semibold">
                            {getInitial(user.displayName || user.email)}
                        </div>
                    </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent align="end" className="w-56">
                    <div className="px-3 py-2">
                        <p className="text-sm font-medium leading-none truncate">{user.displayName || "未命名使用者"}</p>
                        <p className="text-xs text-muted-foreground truncate">{user.email}</p>
                    </div>
                    <DropdownMenuSeparator />
                    <DropdownMenuItem onClick={() => navigate("/settings/account")} className="px-3 py-2 cursor-pointer">
                        <Settings className="w-4 h-4 mr-2" />
                        帳號設定
                    </DropdownMenuItem>
                    <DropdownMenuItem onClick={handleLogout} className="px-3 py-2 cursor-pointer">
                        <LogOut className="w-4 h-4 mr-2" />
                        登出
                    </DropdownMenuItem>
                </DropdownMenuContent>
            </DropdownMenu>
        </header>
    );
}
