import { Button, Modal } from 'antd';
import type { ReactNode } from 'react';

interface ConfirmDialogProps {
    open: boolean;
    title: string;
    children?: ReactNode;
    confirmText?: string;
    pending?: boolean;
    onConfirm: () => void;
    onCancel: () => void;
}

/** 刪除前再問一次 */
export default function ConfirmDialog({ open, title, children, confirmText = '刪除', pending, onConfirm, onCancel }: ConfirmDialogProps) {
    return (
        <Modal
            open={open}
            title={title}
            onCancel={onCancel}
            width={{ xs: '100%', sm: 440 }}
            destroyOnHidden
            footer={
                <div className="flex flex-wrap justify-end gap-2">
                    <Button autoInsertSpace={false} onClick={onCancel}>
                        取消
                    </Button>
                    <Button autoInsertSpace={false} type="primary" danger loading={pending} disabled={pending} onClick={onConfirm}>
                        {confirmText}
                    </Button>
                </div>
            }
        >
            {children && <div className="text-gray-600 dark:text-gray-300 [&_p]:m-0">{children}</div>}
        </Modal>
    );
}
