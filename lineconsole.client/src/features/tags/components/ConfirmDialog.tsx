import type { ReactNode } from 'react';

import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';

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
        <Dialog open={open} onOpenChange={(o) => !o && onCancel()}>
            <DialogContent className="max-w-md">
                <DialogHeader>
                    <DialogTitle>{title}</DialogTitle>
                    {children && <DialogDescription asChild><div>{children}</div></DialogDescription>}
                </DialogHeader>
                <div className="flex justify-end gap-2">
                    <Button variant="outline" onClick={onCancel}>
                        取消
                    </Button>
                    <Button variant="destructive" disabled={pending} onClick={onConfirm}>
                        {confirmText}
                    </Button>
                </div>
            </DialogContent>
        </Dialog>
    );
}
