import { Button, Divider, Modal, Typography } from "antd";
import { useState } from "react";
import { v4 as uuidv4 } from "uuid";

import type {
    MenuArea,
    MenuSize
} from "../../types";

// 前端額外附加 id 用於編輯
type RichMenuAreaWithId = MenuArea & { id: string };

interface Preset {
  label: string;
  columns: number;
  rows: number;
  size: MenuSize;
}

// LINE 圖文選單常用的兩種尺寸
const FULL: MenuSize = { width: 2500, height: 1686 };
const HALF: MenuSize = { width: 2500, height: 843 };

const presets: Preset[] = [
    { label: "6欄 1列", columns: 6, rows: 1, size: HALF },
    { label: "3欄 2列", columns: 3, rows: 2, size: FULL },
    { label: "2欄 2列", columns: 2, rows: 2, size: FULL },
    { label: "1欄 6列", columns: 1, rows: 6, size: FULL },
];

interface Props {
  trigger: React.ReactNode;
  onApply: (areas: RichMenuAreaWithId[], size: MenuSize) => void;
}

export function PresetLayoutDialog({ trigger, onApply }: Props) {
    const [open, setOpen] = useState(false);

    const generateAreas = (
        cols: number,
        rows: number,
        size: MenuSize
    ): RichMenuAreaWithId[] => {
        const { width, height } = size;
        const cellWidth = Math.round(width / cols);
        const cellHeight = Math.round(height / rows);

        const areas: RichMenuAreaWithId[] = [];

        for (let row = 0; row < rows; row++) {
            for (let col = 0; col < cols; col++) {
                areas.push({
                    id: uuidv4(),
                    bounds: {
                        x: col * cellWidth,
                        y: row * cellHeight,
                        width: cellWidth,
                        height: cellHeight,
                    },
                    action: { type: "none" },
                });
            }
        }

        return areas;
    };

    const handleSelectPreset = (preset: Preset) => {
        const areas = generateAreas(preset.columns, preset.rows, preset.size);
        onApply(areas, preset.size);
        setOpen(false);
    };

    const handleFreeDraw = () => {
        // 自由劃分：畫布 2500x1686
        onApply([], FULL);
        setOpen(false);
    };

    return (
        <>
            <span className="inline-flex" onClick={() => setOpen(true)}>
                {trigger}
            </span>
            <Modal title="選擇版型" open={open} onCancel={() => setOpen(false)} footer={null} width={{ xs: "100%", sm: 520 }}>
                <Typography.Paragraph type="secondary">
                    選一個常用的格子排法，會自動把圖片切成一樣大的區塊；之後再幫每一塊設定點下去要做什麼。
                </Typography.Paragraph>
                <div className="grid grid-cols-2 gap-3">
                    {presets.map((preset) => (
                        <Button
                            key={preset.label}
                            onClick={() => handleSelectPreset(preset)}
                            style={{ height: "auto", padding: 12, display: "flex", flexDirection: "column", alignItems: "stretch", gap: 8 }}
                        >
                            <span className="text-left whitespace-normal">
                                {preset.label}（{preset.columns}x{preset.rows}） - {preset.size.width}x{preset.size.height}
                            </span>
                            <span
                                aria-hidden
                                className="grid w-full gap-0.5 rounded border border-gray-300 bg-gray-300 overflow-hidden"
                                style={{
                                    aspectRatio: `${preset.size.width} / ${preset.size.height}`,
                                    gridTemplateColumns: `repeat(${preset.columns}, 1fr)`,
                                    gridTemplateRows: `repeat(${preset.rows}, 1fr)`,
                                }}
                            >
                                {Array.from({ length: preset.columns * preset.rows }, (_, i) => (
                                    <span key={i} className="bg-green-50" />
                                ))}
                            </span>
                        </Button>
                    ))}
                </div>

                <Divider />
                <div className="flex flex-wrap items-center justify-between gap-2">
                    <Typography.Text type="secondary">不使用預設樣板？</Typography.Text>
                    <Button onClick={handleFreeDraw}>自由切割</Button>
                </div>
            </Modal>
        </>
    );
}
