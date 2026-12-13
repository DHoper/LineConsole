import { Input, Select } from "antd";

import { MenuAction } from "../../types";

interface Props {
  value: MenuAction;
  onChange: (val: MenuAction) => void;
}

export function ActionSelector({ value, onChange }: Props) {
    const handleTypeChange = (type: MenuAction["type"]) => {
        switch (type) {
        case "message":
            onChange({ type, text: "" });
            break;
        case "uri":
            onChange({ type, uri: "" });
            break;
        case "richmenuswitch":
            onChange({ type, richMenuAliasId: "" });
            break;
        case "postback":
            onChange({ type, data: "" });
            break;
        default:
            onChange({ type: "none" });
            break;
        }
    };

    return (
        <div className="space-y-2">
            <Select<MenuAction["type"]>
                className="w-full"
                value={value.type}
                onChange={handleTypeChange}
                placeholder="請選擇動作類型"
                virtual={false}
                options={[
                    { value: "none", label: "無動作" },
                    { value: "message", label: "傳送文字" },
                    { value: "uri", label: "開啟網址" },
                    { value: "richmenuswitch", label: "切換選單" },
                    { value: "postback", label: "Postback" },
                ]}
            />

            {value.type === "message" && (
                <Input
                    placeholder="輸入要傳送的訊息"
                    value={value.text ?? ""}
                    onChange={(e) => onChange({ type: "message", text: e.target.value })}
                />
            )}
            {value.type === "uri" && (
                <Input
                    placeholder="輸入網址（https://...）"
                    value={value.uri ?? ""}
                    onChange={(e) => onChange({ type: "uri", uri: e.target.value })}
                />
            )}
            {value.type === "richmenuswitch" && (
                <Input
                    placeholder="輸入 richMenuAliasId"
                    value={value.richMenuAliasId ?? ""}
                    onChange={(e) =>
                        onChange({ type: "richmenuswitch", richMenuAliasId: e.target.value })
                    }
                />
            )}
            {value.type === "postback" && (
                <Input
                    placeholder="輸入 data"
                    value={value.data ?? ""}
                    onChange={(e) => onChange({ type: "postback", data: e.target.value })}
                />
            )}
        </div>
    );
}
