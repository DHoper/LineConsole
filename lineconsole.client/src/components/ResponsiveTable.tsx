import { Card, Empty, Grid, Pagination, Spin, Table, type TableProps } from 'antd';
import type { ColumnType } from 'antd/es/table';
import type { ReactNode } from 'react';

type DataIndex = string | number | readonly (string | number)[];

type Props<T> = TableProps<T> & {
    /**
     * 手機上每一筆要怎麼顯示成卡片。沒給就自動排：每個欄位一行「欄位名稱：內容」。
     */
    mobileCard?: (record: T, index: number) => ReactNode;
};

/**
 * 電腦上是表格；手機（寬度小於 768）上改成一張一張卡片，不用左右捲。
 * 用法跟 Ant Design 的 Table 一樣。
 */
export default function ResponsiveTable<T extends object>({ mobileCard, ...props }: Props<T>) {
    const screens = Grid.useBreakpoint();
    const isMobile = screens.md === false;

    if (!isMobile) {
        return <Table<T> scroll={{ x: 'max-content' }} {...props} />;
    }

    const { dataSource = [], columns = [], loading, rowKey, pagination, locale } = props;
    const keyOf = (record: T, index: number) =>
        typeof rowKey === 'function' ? rowKey(record) : rowKey ? String((record as Record<string, unknown>)[rowKey as string]) : index;

    const autoCard = (record: T, index: number) => (
        <Card size="small">
            <dl className="space-y-1.5">
                {(columns as ColumnType<T>[])
                    .filter((c) => c.title && !c.hidden)
                    .map((c, i) => {
                        const raw = c.dataIndex !== undefined ? getValue(record, c.dataIndex as DataIndex) : undefined;
                        const content = c.render ? c.render(raw, record, index) : (raw as ReactNode);
                        return (
                            <div key={String(c.key ?? c.dataIndex ?? i)} className="flex gap-3 text-sm">
                                <dt className="w-20 shrink-0 text-gray-500">{c.title as ReactNode}</dt>
                                <dd className="min-w-0 flex-1 break-words">{content as ReactNode}</dd>
                            </div>
                        );
                    })}
            </dl>
        </Card>
    );

    const rows = dataSource as readonly T[];
    const busy = typeof loading === 'boolean' ? loading : !!loading?.spinning;
    // 有分頁設定、而且後端沒給 total（前端自己分頁）時，自己切出這一頁
    const pageSize = pagination ? (pagination.pageSize ?? 10) : rows.length;
    const current = pagination ? (pagination.current ?? 1) : 1;
    const serverPaged = pagination && pagination.total !== undefined && pagination.total > rows.length;
    const visible = pagination && !serverPaged ? rows.slice((current - 1) * pageSize, current * pageSize) : rows;
    const emptyText = locale?.emptyText;

    return (
        <Spin spinning={busy}>
            <div className="space-y-2">
                {visible.length === 0 && !busy ? (
                    typeof emptyText === 'function' ? emptyText() : (emptyText ?? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} />)
                ) : (
                    visible.map((record, i) => <div key={keyOf(record, i)}>{(mobileCard ?? autoCard)(record, i)}</div>)
                )}
                {pagination && (pagination.total ?? rows.length) > pageSize && (
                    <Pagination
                        size="small"
                        align="center"
                        current={current}
                        pageSize={pageSize}
                        total={pagination.total ?? rows.length}
                        onChange={pagination.onChange}
                    />
                )}
            </div>
        </Spin>
    );
}

function getValue(record: object, dataIndex: DataIndex): unknown {
    const path: readonly (string | number)[] = Array.isArray(dataIndex) ? dataIndex : [dataIndex as string | number];
    return path.reduce<unknown>((v, k) => (v == null ? v : (v as Record<string | number, unknown>)[k]), record);
}
