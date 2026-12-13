import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;

public final class StorageInspector {
    private StorageInspector() {
    }

    public static void main(String[] args) throws IOException, InterruptedException {
        Path project = Path.of("StorageInspector.csproj").toAbsolutePath().normalize();
        if (!Files.isRegularFile(project)) {
            System.err.println("Could not find " + project + ". Run this command from the script folder.");
            System.exit(2);
        }

        List<String> command = new ArrayList<>();
        command.add("dotnet");
        command.add("run");
        command.add("--project");
        command.add(project.toString());
        command.add("--");
        for (String arg : args) {
            command.add(arg);
        }

        Process process = new ProcessBuilder(command).inheritIO().start();
        int exitCode;
        try {
            exitCode = process.waitFor();
        } catch (InterruptedException exception) {
            process.destroy();
            Thread.currentThread().interrupt();
            throw exception;
        }
        if (exitCode != 0) {
            System.exit(exitCode);
        }
    }
}
