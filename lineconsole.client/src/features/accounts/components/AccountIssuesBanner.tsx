import { Alert } from 'antd';
import { Link, useLocation } from 'react-router-dom';

import { useBlockingIssues } from '../lib/useLineFeatures';

/** 每一頁上方：目前官方帳號有會擋住功能的問題時提醒，點進去看怎麼處理（官方帳號頁本身就有檢查清單，不重複顯示） */
export default function AccountIssuesBanner() {
    const issues = useBlockingIssues();
    const { pathname } = useLocation();
    if (issues.length === 0 || pathname.startsWith('/accounts')) return null;
    return (
        <Alert
            className="!mb-4"
            type="warning"
            showIcon
            title={
                <span>
                    {issues.join('；')}。<Link to="/accounts" className="ms-1 underline">看怎麼處理</Link>
                </span>
            }
        />
    );
}
