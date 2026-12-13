import { Form, Input, Modal, Select } from "antd";

import type { MenuAction } from "../../types";

interface Props {
  open: boolean;
  onClose: () => void;
  label: string;
  action: MenuAction;
  onChange: (data: { label: string; action: MenuAction }) => void;
}

export function AreaSettingsDialog({ open, onClose, label, action, onChange }: Props) {
    const handleTypeChange = (type: MenuAction["type"]) => {
        let nextAction: MenuAction;
        switch (type) {
        case "message":
            nextAction = { type: "message", text: "" };
            break;
        case "uri":
            nextAction = { type: "uri", uri: "" };
            break;
        case "richmenuswitch":
            nextAction = { type: "richmenuswitch", richMenuAliasId: "" };
            break;
        case "postback":
            nextAction = { type: "postback", data: "" };
            break;
        default:
            nextAction = { type: "none" };
            break;
        }
        onChange({ label, action: nextAction });
    };

    const handleActionChange = <K extends keyof MenuAction>(
        key: K,
        value: MenuAction[K]
    ) => {
        onChange({ label, action: { ...action, [key]: value } });
    };

    return (
        <Modal title="區塊設定" open={open} onCancel={onClose} footer={null}>
            <Form layout="vertical" component="div">
                {/* 顯示文字 */}
                <Form.Item label="顯示文字">
                    <Input
                        value={label}
                        onChange={(e) => onChange({ label: e.target.value, action })}
                        placeholder="請輸入顯示文字"
                    />
                </Form.Item>

                {/* 動作類型 */}
                <Form.Item label="觸發動作">
                    <Select<MenuAction["type"]>
                        value={action.type}
                        onChange={handleTypeChange}
                        placeholder="選擇一個動作類型"
                        virtual={false}
                        options={[
                            { value: "none", label: "無動作" },
                            { value: "message", label: "傳送文字訊息" },
                            { value: "uri", label: "開啟網址" },
                            { value: "richmenuswitch", label: "切換選單" },
                            { value: "postback", label: "Postback" },
                        ]}
                    />
                </Form.Item>

                {/* 動作內容 */}
                {action.type === "message" && (
                    <Form.Item label="文字內容">
                        <Input
                            value={action.text ?? ""}
                            onChange={(e) => handleActionChange("text", e.target.value)}
                            placeholder="請輸入文字"
                        />
                    </Form.Item>
                )}

                {action.type === "uri" && (
                    <Form.Item label="網址">
                        <Input
                            value={action.uri ?? ""}
                            onChange={(e) => handleActionChange("uri", e.target.value)}
                            placeholder="https://"
                        />
                    </Form.Item>
                )}

                {action.type === "richmenuswitch" && (
                    <Form.Item label="Rich Menu Alias ID">
                        <Input
                            value={action.richMenuAliasId ?? ""}
                            onChange={(e) => handleActionChange("richMenuAliasId", e.target.value)}
                            placeholder="別名 ID"
                        />
                    </Form.Item>
                )}

                {action.type === "postback" && (
                    <Form.Item label="資料參數 (data)">
                        <Input
                            value={action.data ?? ""}
                            onChange={(e) => handleActionChange("data", e.target.value)}
                            placeholder="postback data"
                        />
                    </Form.Item>
                )}
            </Form>
        </Modal>
    );
}
