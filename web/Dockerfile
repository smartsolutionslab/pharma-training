# The web app's production build, which the edge's image carries in ./wwwroot and serves (src/AppHost/Wiring/WebBuild.cs,
# docs/adr/0005). The context is the pnpm workspace, web/, so its lockfile is in it. The image is only built, never run:
# its last stage holds the build output alone, where Aspire copies it from (/app/dist).
FROM node:26.15.1-slim@sha256:a74d637856659a6f5bb7e8e815a0c9c0be1901711ae0d0279c1e8a53e8d0c27e AS build
WORKDIR /web
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
COPY app/package.json app/
# Node.js ships no corepack since 25 (#549). packageManager pins pnpm's version ("pnpm@<version>"), so it stays in one place.
RUN npm install --global "$(node --print "require('./package.json').packageManager")"
RUN --mount=type=cache,target=/root/.local/share/pnpm/store pnpm install --frozen-lockfile
COPY app/ app/
# The build the app runs (#612): the commit and the UTC time of the deploy, which the AppHost passes on a deploy. Without
# them (CI's image build) they stay empty and the app's footer says dev. A RUN sees an ARG as an environment variable.
ARG WEB_BUILD_COMMIT=""
ARG WEB_BUILD_TIME=""
RUN pnpm --filter app build

FROM scratch
COPY --from=build /web/app/dist /app/dist
