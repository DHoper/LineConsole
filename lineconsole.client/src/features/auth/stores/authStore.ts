import { create } from 'zustand';
import { persist } from 'zustand/middleware';

/**
 * 只記「目前選的工作區」（不是機密：只是偏好）。登入狀態本身在 httpOnly Cookie，由後端判斷，
 * 前端用 useMe() 問後端「我是誰」。
 */
interface WorkspaceState {
    workspaceId: string | null;
    setWorkspaceId: (id: string | null) => void;
}

export const useWorkspaceStore = create<WorkspaceState>()(
    persist(
        (set) => ({
            workspaceId: null,
            setWorkspaceId: (id) => set({ workspaceId: id }),
        }),
        { name: 'lineconsole-workspace' },
    ),
);
