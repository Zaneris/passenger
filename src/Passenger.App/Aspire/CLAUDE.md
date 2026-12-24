# Aspire

Its containers are in ../Containers.

- **Aspire.** `AspireController` checks bearer tokens first; a resource's state only through `AspireStates`; an
  AppHost of another language only through `AppHostScripts`; the dashboard's page `DashboardAddress.PageFrom`, its
  token given as `ASPIRE_DASHBOARD_FRONTEND_BROWSERTOKEN`, never `AppHost__BrowserToken`, its telemetry key as the
  dashboard's first and second (`AspireVariables.DashboardApiKey`, `DashboardSecondApiKey`), as an AppHost keeping no
  user secrets makes its own first; a Functions app runs through `func start` (`FunctionsHost`); deploy logins are
  read from each tool's files, never by running a cloud CLI; metrics only while shown.
