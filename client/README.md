# Request Manager client

Standalone Angular client for the Request Manager API.

## Run locally

1. Start SQL Server Express and the API from the solution root:

   ```powershell
   dotnet run --project src\Api --launch-profile https
   ```

2. Trust the local ASP.NET HTTPS development certificate if needed:

   ```powershell
   dotnet dev-certs https --trust
   ```

3. Install and start the client:

   ```powershell
   cd client
   npm install
   npm start
   ```

   Open `http://localhost:4200`. The API URL is configured in
   `src/environments/environment.ts` and defaults to `https://localhost:7198/api`.

## Build and test

```powershell
npm run build
npx ng test --watch=false
```
