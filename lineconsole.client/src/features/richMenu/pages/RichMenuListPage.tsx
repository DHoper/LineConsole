import { Alert, Button, Card, Empty, Modal, Skeleton } from "antd";
import { LayoutGrid, Plus } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router-dom";

import Page from "@/components/Page";
import { useCurrentAccount } from "@/features/accounts/stores/currentAccount";
import { toast } from '@/libs/ui/toast';

import { useClearDefaultRichMenu, useDeleteRichMenu, useSetDefaultRichMenu } from "../api/useRichMenuMutation";
import { useDefaultRichMenu, useRichMenuList, useRichMenuSchedules } from "../api/useRichMenuQuery";
import RichMenuCard from "../components/RichMenuCard";
import RichMenuEditor from "../components/RichMenuEditor";
import ScheduleDialog from "../components/ScheduleDialog";
import SchedulesPanel from "../components/SchedulesPanel";
import type { RichMenuSchedule } from "../types";
import { formatTime } from "../utils/schedule";

/** 卡片上的排程提示：進行中的優先，其次是最近一個待執行的 */
const scheduleLabelOf = (schedules: RichMenuSchedule[], richMenuId: string) => {
    const mine = schedules.filter((s) => s.richMenuId === richMenuId);
    const active = mine.find((s) => s.status === "Active");
    if (active) return `排程進行中，${formatTime(active.endTime)} 結束後還原`;
    const next = mine.filter((s) => s.status === "Pending").sort((a, b) => a.startTime.localeCompare(b.startTime))[0];
    return next ? `排程：${formatTime(next.startTime)} ～ ${formatTime(next.endTime)}` : undefined;
};

export default function RichMenuListPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? "";
    const [editor, setEditor] = useState<{ open: boolean; templateId?: string }>({ open: false });
    const [scheduling, setScheduling] = useState<{ richMenuId: string; name: string } | null>(null);
    const [imageErrors, setImageErrors] = useState<Record<string, boolean>>({});

    const { data, isLoading, isError } = useRichMenuList(accountId);
    const { data: defaultMenu } = useDefaultRichMenu(accountId, !!accountId);
    const { data: schedules = [] } = useRichMenuSchedules(accountId);

    const deleteMutation = useDeleteRichMenu(accountId);
    const setDefaultMutation = useSetDefaultRichMenu(accountId);
    const clearDefaultMutation = useClearDefaultRichMenu(accountId);

    const handleToggleDefault = (id: string) => {
        if (id === defaultMenu?.data?.richMenuId) {
            clearDefaultMutation.mutate(undefined, { onSuccess: () => toast.success("預設選單已清除") });
        } else {
            setDefaultMutation.mutate(id, { onSuccess: () => toast.success("預設選單已更新") });
        }
    };

    if (!account) {
        return (
            <Page title="圖文選單管理" description="設定聊天室下方的大按鈕選單，讓好友一點就能看優惠、訂位、找客服。">
                <Card>
                    <Empty description="還沒有綁定 LINE 官方帳號，綁定後才能設定圖文選單">
                        <Link to="/accounts">
                            <Button type="primary">去綁定官方帳號</Button>
                        </Link>
                    </Empty>
                </Card>
            </Page>
        );
    }

    const editorTitle = editor.templateId ? "以此為範本建立新選單" : "新增圖文選單";

    return (
        <Page
            title="圖文選單管理"
            description={`官方帳號：${account.channelName}。聊天室下方的大按鈕選單，可以設預設、也可以排程在指定時段自動上線。`}
            width="wide"
            extra={
                <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditor({ open: true })}>
                    新增選單
                </Button>
            }
        >
            <Card
                title={
                    <span className="flex items-center gap-2">
                        <LayoutGrid size={18} />
                        我的選單
                    </span>
                }
            >
                {isLoading ? (
                    <Skeleton active paragraph={{ rows: 6 }} />
                ) : isError ? (
                    <Alert type="error" showIcon title="載入失敗，請稍後再試" />
                ) : data?.data?.length ? (
                    <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4">
                        {data.data.map((menu) => (
                            <RichMenuCard
                                key={menu.richMenuId}
                                menu={menu}
                                isDefault={defaultMenu?.data?.richMenuId === menu.richMenuId}
                                hasImageError={imageErrors[menu.richMenuId] || !menu.imageBase64}
                                scheduleLabel={scheduleLabelOf(schedules, menu.richMenuId)}
                                onEdit={() => setEditor({ open: true, templateId: menu.richMenuId })}
                                onSchedule={() => setScheduling({ richMenuId: menu.richMenuId, name: menu.name })}
                                onDelete={() => deleteMutation.mutate(menu.richMenuId, { onSuccess: () => toast.success("已刪除選單") })}
                                onToggleDefault={() => handleToggleDefault(menu.richMenuId)}
                                onImageError={() => setImageErrors((prev) => ({ ...prev, [menu.richMenuId]: true }))}
                            />
                        ))}
                    </div>
                ) : (
                    <Empty description="尚未建立任何圖文選單">
                        <Button type="primary" icon={<Plus size={16} />} onClick={() => setEditor({ open: true })}>
                            建立第一個選單
                        </Button>
                    </Empty>
                )}
            </Card>

            <SchedulesPanel accountId={accountId} schedules={schedules} />

            <Modal
                title={editorTitle}
                open={editor.open}
                onCancel={() => setEditor({ open: false })}
                footer={null}
                width={{ xs: "100%", md: 900, xl: 1040 }}
                destroyOnHidden
                // 編輯到一半點到旁邊不要整個關掉（會丟掉已經劃好的區塊）
                mask={{ closable: false }}
                styles={{ body: { paddingTop: 8 } }}
            >
                {editor.open && (
                    <RichMenuEditor
                        key={editor.templateId ?? "new"}
                        accountId={accountId}
                        templateId={editor.templateId}
                        onSuccess={() => setEditor({ open: false })}
                    />
                )}
            </Modal>

            <ScheduleDialog accountId={accountId} menu={scheduling} onClose={() => setScheduling(null)} />
        </Page>
    );
}
