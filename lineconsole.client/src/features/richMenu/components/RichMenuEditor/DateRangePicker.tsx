import { DatePicker, Form } from "antd";
import dayjs from "dayjs";

interface Props {
    startAt: string;
    endAt: string;
    onChange: (val: { startAt: string; endAt: string }) => void;
}

export function DateRangePicker({ startAt, endAt, onChange }: Props) {
    const start = startAt && dayjs(startAt).isValid() ? dayjs(startAt) : null;
    const end = endAt && dayjs(endAt).isValid() ? dayjs(endAt) : null;

    return (
        <Form.Item label="排程時間" layout="vertical">
            <DatePicker.RangePicker
                className="w-full"
                format="YYYY/MM/DD"
                value={[start, end]}
                placeholder={["開始日期", "結束日期"]}
                onChange={(range) => {
                    const [from, to] = range ?? [];
                    if (from && to) {
                        onChange({ startAt: from.startOf("day").toISOString(), endAt: to.startOf("day").toISOString() });
                    }
                }}
            />
        </Form.Item>
    );
}
