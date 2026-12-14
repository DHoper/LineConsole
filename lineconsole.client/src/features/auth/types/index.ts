export type WorkspaceRole = 'Owner' | 'Admin' | 'Member';

export const roleNames: Record<WorkspaceRole, string> = {
    Owner: '擁有者',
    Admin: '管理員',
    Member: '成員',
};

const roleRank: Record<WorkspaceRole, number> = { Member: 1, Admin: 2, Owner: 3 };

/** 角色至少是 required（擁有者 > 管理員 > 成員） */
export const atLeast = (role: WorkspaceRole | undefined, required: WorkspaceRole) =>
    !!role && roleRank[role] >= roleRank[required];

/** 註冊 */
export interface RegisterInput {
    email: string;
    password: string;
    displayName?: string;
    /** 店家名稱；沒填就用「顯示名稱的店」 */
    workspaceName?: string;
    /** 從邀請連結註冊時帶的邀請碼：直接加入那個店家 */
    invitationToken?: string;
    /** 從開店邀請信註冊時帶的邀請碼（內部測試期間只開放受邀的人註冊） */
    signupToken?: string;
}

export interface RegisterResult {
    userId: string;
    /** 要先到信箱點驗證連結才能登入 */
    emailConfirmationRequired: boolean;
}

export interface LoginInput {
    email: string;
    password: string;
}

export interface WorkspaceMembership {
    id: string;
    name: string;
    role: WorkspaceRole;
}

/** 目前登入的人 */
export interface CurrentUser {
    userId: string;
    email: string;
    displayName: string;
    /** 平台角色：User 或 Admin（平台管理員） */
    role: string;
    emailConfirmed: boolean;
    workspaces: WorkspaceMembership[];
}

/** 登入結果（登入憑證在 httpOnly Cookie；回應裡的 token 給 API 工具用，網頁不存） */
export interface LoginResult {
    token: string;
    expiresAt: number;
    user: CurrentUser;
}
