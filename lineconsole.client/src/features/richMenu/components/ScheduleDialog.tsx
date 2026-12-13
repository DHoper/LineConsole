import { Alert, Button, DatePicker, Form, Modal, Space } from 'antd';
import dayjs, { type Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';

import { toast } from '@/libs/ui/toast';

import { useCreateSchedule } from '../api/useRichMenuMutation';

const TIME_FORMAT = 'YYYY-MM-DD HH:mm';

/** 手機上日曆和時間並排會比螢幕寬，改成上下排 */
const PICKER_POPUP = 'max-sm:[&_.ant-picker-datetime-panel]:flex-col max-sm:[&_.ant-picker-time-panel]:border-t max-sm:[&_.ant-picker-time-panel]:border-gray-100';

const defaultWindow = () => {
    const start = dayjs().add(5, 'minute').second(0).millisecond(0);
    return { start, end: start.add(1, 'hour') };
};

interface Props {
    accountId: string;
    menu: { richMenuId: string; name: string } | null;
    onClose: () => void;
}

/** 設定排程：開始時把這個選單設成預設，結束時自動還原成原本的預設選單 */
export default function ScheduleDialog({ accountId, menu, onClose }: Props) {
    const [range, setRange] = useState<{ start: Dayjs | null; end: Dayjs | null }>(defaultWindow);
    const create = useCreateSchedule(accountId);

    useEffect(() => {
        if (menu) setRange(defaultWindow());
    }, [menu]);

    const submit = () => {
        if (!menu) return;
        if (!range.start || !range.end) return toast.error('請選擇開始和結束時間');
        const start = range.start.second(0).millisecond(0).toDate();
        const end = range.end.second(0).millisecond(0).toDate();
        if (!(end > start)) return toast.error('結束時間要晚於開始時間');
        if (end <= new Date()) return toast.error('結束時間已經過了');

        create.mutate(
            { richMenuId: menu.richMenuId, startTime: start.toISOString(), endTime: end.toISOString() },
            {
                onSuccess: () => {
                    toast.success('排程已建立，時間到會自動切換');
                    onClose();
                },
            },
        );
    };

    return (
        <Modal
            title={`排程：${menu?.name ?? ''}`}
            open={!!menu}
            onCancel={onClose}
            footer={
                <Space wrap className="justify-end">
                    <Button onClick={onClose} disabled={create.isPending}>
                        取消
                    </Button>
                    <Button type="primary" onClick={submit} loading={create.isPending}>
                        {create.isPending ? '建立中...' : '建立排程'}
                    </Button>
                </Space>
            }
        >
            <div className="space-y-4">
                <Alert
                    type="info"
                    showIcon
                    title="開始時把這個選單設成預設；結束時自動還原成排程前的預設選單（如果中途有人手動換過，就不會去動它）。"
                />
                <Form layout="vertical" component="div">
                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-x-4">
                        <Form.Item label="開始" htmlFor="schedule-start">
                            <DatePicker
                                id="schedule-start"
                                showTime={{ format: 'HH:mm' }}
                                format={TIME_FORMAT}
                                value={range.start}
                                onChange={(v) => setRange((r) => ({ ...r, start: v }))}
                                className="w-full"
                                classNames={{ popup: { root: PICKER_POPUP } }}
                                getPopupContainer={(el) => el.parentElement ?? document.body}
                                placeholder="選擇開始時間"
                            />
                        </Form.Item>
                        <Form.Item label="結束" htmlFor="schedule-end">
                            <DatePicker
                                id="schedule-end"
                                showTime={{ format: 'HH:mm' }}
                                format={TIME_FORMAT}
                                value={range.end}
                                onChange={(v) => setRange((r) => ({ ...r, end: v }))}
                                className="w-full"
                                classNames={{ popup: { root: PICKER_POPUP } }}
                                getPopupContainer={(el) => el.parentElement ?? document.body}
                                placeholder="選擇結束時間"
                            />
                        </Form.Item>
                    </div>
                </Form>
            </div>
        </Modal>
    );
}
