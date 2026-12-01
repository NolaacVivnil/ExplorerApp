using UnityEngine;
using System.Collections.Generic;

public class MazeGenerator : MonoBehaviour
{
    // Bitmask directions
    [System.Flags]
    public enum Direction
    {
        North = 1, // 0001
        East = 2,  // 0010
        South = 4, // 0100
        West = 8   // 1000
    }

    [Header("Maze Settings")]
    [Tooltip("Default size is 7x7")]
    public int width = 7;
    public int height = 7;

    // 2D array storing bitmask values for each cell's walls
    private int[,] mazeData;

    // Start coordinates (Top-Left)
    private readonly Vector2Int startPos = new Vector2Int(0, 0);
    
    // End coordinates (Bottom-Right)
    private Vector2Int endPos;

    void Start()
    {
        endPos = new Vector2Int(width - 1, height - 1);
        GenerateMaze();
        PrintMazeToConsole();
    }

    public void GenerateMaze()
    {
        mazeData = new int[width, height];

        // Step 1: Initialize all cells with all 4 walls intact
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                mazeData[x, y] = (int)(Direction.North | Direction.East | Direction.South | Direction.West);
            }
        }

        bool[,] visited = new bool[width, height];
        Stack<Vector2Int> stack = new Stack<Vector2Int>();

        // Step 2: Start at the top-left corner
        Vector2Int current = startPos;
        visited[current.x, current.y] = true;
        stack.Push(current);

        // Step 3: Recursive Backtracking loop
        while (stack.Count > 0)
        {
            current = stack.Peek();
            List<(Vector2Int neighbor, Direction fromDir, Direction toDir)> unvisitedNeighbors = GetUnvisitedNeighbors(current, visited);

            if (unvisitedNeighbors.Count > 0)
            {
                // Choose a random unvisited neighbor
                var choice = unvisitedNeighbors[Random.Range(0, unvisitedNeighbors.Count)];

                // Carve passage: Remove wall from current cell and corresponding wall from neighbor cell
                mazeData[current.x, current.y] &= ~(int)choice.toDir;
                mazeData[choice.neighbor.x, choice.neighbor.y] &= ~(int)choice.fromDir;

                // Mark neighbor as visited and push to stack
                visited[choice.neighbor.x, choice.neighbor.y] = true;
                stack.Push(choice.neighbor);
            }
            else
            {
                // Backtrack if no unvisited neighbors exist
                stack.Pop();
            }
        }
    }

    private List<(Vector2Int neighbor, Direction fromDir, Direction toDir)> GetUnvisitedNeighbors(Vector2Int pos, bool[,] visited)
    {
        var list = new List<(Vector2Int, Direction, Direction)>();

        // North (y - 1)
        if (pos.y > 0 && !visited[pos.x, pos.y - 1])
            list.Add((new Vector2Int(pos.x, pos.y - 1), Direction.South, Direction.North));

        // South (y + 1)
        if (pos.y < height - 1 && !visited[pos.x, pos.y + 1])
            list.Add((new Vector2Int(pos.x, pos.y + 1), Direction.North, Direction.South));

        // East (x + 1)
        if (pos.x < width - 1 && !visited[pos.x + 1, pos.y])
            list.Add((new Vector2Int(pos.x + 1, pos.y), Direction.West, Direction.East));

        // West (x - 1)
        if (pos.x > 0 && !visited[pos.x - 1, pos.y])
            list.Add((new Vector2Int(pos.x - 1, pos.y), Direction.East, Direction.West));

        return list;
    }

    // Helper method to visualize the maze structure in the Unity Console
    private void PrintMazeToConsole()
    {
        string output = $"Generated Maze ({width}x{height})\nStart: {startPos} | End: {endPos}\n";
        
        for (int y = 0; y < height; y++)
        {
            string topLine = "";
            string midLine = "";

            for (int x = 0; x < width; x++)
            {
                topLine += ((mazeData[x, y] & (int)Direction.North) != 0) ? "+---" : "+   ";
            }
            topLine += "+";
            output += topLine + "\n";

            for (int x = 0; x < width; x++)
            {
                bool isWestWall = (mazeData[x, y] & (int)Direction.West) != 0;
                string cellContent = "   ";
                
                if (x == startPos.x && y == startPos.y) cellContent = " S ";
                else if (x == endPos.x && y == endPos.y) cellContent = " E ";

                midLine += (isWestWall ? "|" : " ") + cellContent;
            }
            midLine += ((mazeData[width - 1, y] & (int)Direction.East) != 0) ? "|" : " ";
            output += midLine + "\n";
        }

        string bottomLine = "";
        for (int x = 0; x < width; x++)
        {
            bottomLine += "+---";
        }
        bottomLine += "+";
        output += bottomLine;

        Debug.Log(output);
    }
}