import { App, Button, Card, Dropdown, Empty, type MenuProps,Tag, Typography } from "antd";
import { CalendarClock, Check, Copy, MoreVertical, Star, Trash2 } from "lucide-react";

import { type RichMenuWithImageResult } from "../types";

type Props = {
    menu: RichMenuWithImageResult;
    isDefault: boolean;
    hasImageError: boolean;
    /** 排程狀態（例如「排程 12/01 10:00 開始」），沒有排程就不給 */
    scheduleLabel?: string;
    onEdit: () => void;
    onSchedule: () => void;
    onDelete: () => void;
    onToggleDefault: () => void;
    onImageError: () => void;
};

export default function RichMenuCard({
    menu,
    isDefault,
    hasImageError,
    scheduleLabel,
    onEdit,
    onSchedule,
    onDelete,
    onToggleDefault,
    onImageError,
}: Props) {
    const { modal } = App.useApp();
    const aspectRatio = menu.width / menu.height;

    const confirmDelete = () =>
        modal.confirm({
            title: `刪除「${menu.name}」？`,
            content: "刪除後好友就看不到這個選單，而且不能復原。",
            okText: "刪除",
            okButtonProps: { danger: true },
            cancelText: "取消",
            onOk: onDelete,
        });

    const items: MenuProps["items"] = [
        { key: "edit", icon: <Copy size={16} />, label: "以此為範本建立新選單", onClick: onEdit },
        { key: "schedule", icon: <CalendarClock size={16} />, label: "設定排程", onClick: onSchedule },
        {
            key: "default",
            icon: isDefault ? <Check size={16} /> : <Star size={16} />,
            label: isDefault ? "目前預設" : "設為預設",
            onClick: onToggleDefault,
        },
        { type: "divider" },
        { key: "delete", icon: <Trash2 size={16} />, label: "刪除", danger: true, onClick: confirmDelete },
    ];

    return (
        <Card
            data-testid="rich-menu-card"
            styles={{ body: { padding: 16 } }}
            cover={
                <div className="relative bg-gray-100" style={{ aspectRatio }}>
                    {!hasImageError ? (
                        <img
                            src={`data:image/jpeg;base64,${menu.imageBase64}`}
                            alt={menu.name}
                            className="absolute inset-0 w-full h-full object-cover"
                            onError={onImageError}
                        />
                    ) : (
                        <div className="absolute inset-0 flex items-center justify-center">
                            <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="尚無選單圖片" />
                        </div>
                    )}
                </div>
            }
        >
            <div className="flex items-start justify-between gap-2">
                <div className="min-w-0 space-y-1">
                    <div className="flex flex-wrap items-center gap-2">
                        <Typography.Title level={5} style={{ margin: 0 }} ellipsis={{ tooltip: menu.name }}>
                            {menu.name}
                        </Typography.Title>
                        {isDefault && <Tag color="green">預設中</Tag>}
                    </div>
                    <Typography.Text type="secondary" className="block text-sm">
                        聊天列文字：{menu.chatBarText}
                    </Typography.Text>
                    <Typography.Text type="secondary" className="block text-xs">
                        {menu.width} × {menu.height}
                    </Typography.Text>
                </div>
                <Dropdown menu={{ items }} trigger={["click"]} placement="bottomRight">
                    <Button type="text" aria-label="更多設定" icon={<MoreVertical size={18} />} />
                </Dropdown>
            </div>
            {scheduleLabel && (
                <Tag color="processing" icon={<CalendarClock size={12} className="mr-1 inline" />} className="mt-3 whitespace-normal">
                    {scheduleLabel}
                </Tag>
            )}
        </Card>
    );
}
