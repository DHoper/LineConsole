import { Card, Form, Input, Select, Typography } from "antd";

import type { MenuAction, MenuArea } from "../../types";

const ACTION_OPTIONS: { value: MenuAction["type"]; label: string }[] = [
    { value: "none", label: "無動作" },
    { value: "message", label: "傳送訊息" },
    { value: "uri", label: "開啟網址" },
    { value: "richmenuswitch", label: "切換選單" },
    { value: "postback", label: "Postback" },
];

interface Props {
  areas: MenuArea[];
  onUpdate: (index: number, newAction: MenuAction) => void;
}

export function AreaConfigList({ areas, onUpdate }: Props) {
    const handleTypeChange = (
        index: number,
        type: MenuAction["type"]
    ) => {
        let newAction: MenuAction;

        switch (type) {
        case "message":
            newAction = { type: "message", text: "" };
            break;
        case "uri":
            newAction = { type: "uri", uri: "" };
            break;
        case "richmenuswitch":
            newAction = { type: "richmenuswitch", richMenuAliasId: "" };
            break;
        case "postback":
            newAction = { type: "postback", data: "" };
            break;
        default:
            newAction = { type: "none" };
            break;
        }

        onUpdate(index, newAction);
    };

    return (
        <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            {areas.map((area, idx) => (
                <Card
                    key={`${area.bounds.x}-${area.bounds.y}-${idx}`}
                    data-testid="area-config"
                    size="small"
                    type="inner"
                    title={
                        <Typography.Title level={5} style={{ margin: 0, color: "inherit" }}>
                            分割區塊 {idx + 1}
                        </Typography.Title>
                    }
                    extra={
                        <Typography.Text type="secondary" className="text-xs">
                            ({area.bounds.x}, {area.bounds.y}) {area.bounds.width}×{area.bounds.height}
                        </Typography.Text>
                    }
                >
                    <Form layout="vertical" component="div">
                        {/* 動作選擇 */}
                        <Form.Item label="動作類型" htmlFor={`area-${idx}-type`} style={{ marginBottom: area.action.type === "none" ? 0 : 12 }}>
                            <Select<MenuAction["type"]>
                                id={`area-${idx}-type`}
                                value={area.action.type}
                                onChange={(value) => handleTypeChange(idx, value)}
                                placeholder="請選擇動作"
                                virtual={false}
                                options={ACTION_OPTIONS}
                            />
                        </Form.Item>

                        {/* 動作參數欄位 */}
                        {area.action.type === "message" && (
                            <Form.Item label="訊息內容" htmlFor={`area-${idx}-text`} style={{ marginBottom: 0 }}>
                                <Input.TextArea
                                    id={`area-${idx}-text`}
                                    placeholder="請輸入要傳送的訊息"
                                    autoSize={{ minRows: 2, maxRows: 6 }}
                                    value={area.action.text ?? ""}
                                    onChange={(e) => onUpdate(idx, { ...area.action, text: e.target.value })}
                                />
                            </Form.Item>
                        )}

                        {area.action.type === "uri" && (
                            <Form.Item label="網址" htmlFor={`area-${idx}-uri`} style={{ marginBottom: 0 }}>
                                <Input
                                    id={`area-${idx}-uri`}
                                    placeholder="https://example.com"
                                    value={area.action.uri ?? ""}
                                    onChange={(e) => onUpdate(idx, { ...area.action, uri: e.target.value })}
                                />
                            </Form.Item>
                        )}

                        {area.action.type === "richmenuswitch" && (
                            <Form.Item label="Rich Menu Alias ID" htmlFor={`area-${idx}-alias`} style={{ marginBottom: 0 }}>
                                <Input
                                    id={`area-${idx}-alias`}
                                    placeholder="請輸入 richMenuAliasId"
                                    value={area.action.richMenuAliasId ?? ""}
                                    onChange={(e) => onUpdate(idx, { ...area.action, richMenuAliasId: e.target.value })}
                                />
                            </Form.Item>
                        )}

                        {area.action.type === "postback" && (
                            <Form.Item label="Postback Data" htmlFor={`area-${idx}-data`} style={{ marginBottom: 0 }}>
                                <Input
                                    id={`area-${idx}-data`}
                                    placeholder="請輸入 postback data"
                                    value={area.action.data ?? ""}
                                    onChange={(e) => onUpdate(idx, { ...area.action, data: e.target.value })}
                                />
                            </Form.Item>
                        )}
                    </Form>
                </Card>
            ))}
        </div>
    );
}
