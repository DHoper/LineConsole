import { Link } from 'react-router-dom';

import { Button } from '@/components/ui/button';

/** 還沒綁定官方帳號時，標籤、分眾頁顯示這個 */
export default function NoAccount({ title }: { title: string }) {
    return (
        <div className="p-6 max-w-6xl mx-auto">
            <h1 className="text-2xl font-bold mb-6">{title}</h1>
            <div className="text-center py-16 border rounded-lg bg-card space-y-4">
                <p className="text-muted-foreground">還沒有綁定 LINE 官方帳號</p>
                <Button asChild>
                    <Link to="/accounts">去綁定官方帳號</Link>
                </Button>
            </div>
        </div>
    );
}
