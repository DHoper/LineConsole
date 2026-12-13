import { Button, Card, Empty } from 'antd';
import { Link } from 'react-router-dom';

import Page from '@/components/Page';

/** 還沒綁定官方帳號時，標籤、分眾頁顯示這個 */
export default function NoAccount({ title }: { title: string }) {
    return (
        <Page title={title}>
            <Card>
                <Empty
                    className="py-8"
                    description={
                        <div className="space-y-1">
                            <div>還沒有綁定 LINE 官方帳號</div>
                            <div className="text-xs text-gray-500">先把你的 LINE 官方帳號接上來，才能使用這一頁。</div>
                        </div>
                    }
                >
                    <Link to="/accounts">
                        <Button type="primary">去綁定官方帳號</Button>
                    </Link>
                </Empty>
            </Card>
        </Page>
    );
}
