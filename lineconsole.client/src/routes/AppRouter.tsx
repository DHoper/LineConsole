import { Spin } from "antd";
import { Suspense } from "react";
import { useRoutes } from "react-router-dom";

import { routes } from "./RouteConfig";

export default function AppRouter() {
    return (
        <Suspense fallback={
            <div className="flex h-screen justify-center items-center">
                <Spin size="large" />
            </div>
        }>
            {useRoutes(routes)}
        </Suspense>
    );
}
