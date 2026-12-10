# The web app's production build, which the edge's image carries in ./wwwroot and serves (src/AppHost/Wiring/WebBuild.cs,
# docs/adr/0005). The context is the pnpm workspace, web/, so its lockfile is in it. The image is only built, never run:
# its last stage holds the build output alone, where Aspire copies it from (/app/dist).
FROM node:26.14.0-slim@sha256:0266f6c9d930c7e62881a56f737231ea23fc02b0e96703da0784a09032f71389 AS build
# Node 26's image ships no corepack, which reads the pnpm version from package.json's packageManager (#549).
RUN npm install --global corepack@0.36.0 && corepack enable
WORKDIR /web
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
COPY app/package.json app/
RUN --mount=type=cache,target=/root/.local/share/pnpm/store pnpm install --frozen-lockfile
COPY app/ app/
# The build the app runs (#612): the commit and the UTC time of the deploy, which the AppHost passes on a deploy. Without
# them (CI's image build) they stay empty and the app's footer says dev. A RUN sees an ARG as an environment variable.
ARG WEB_BUILD_COMMIT=""
ARG WEB_BUILD_TIME=""
RUN pnpm --filter app build

FROM scratch
COPY --from=build /web/app/dist /app/dist

# verify #782: a web file a .NET test reads; this pull request is never merged.
